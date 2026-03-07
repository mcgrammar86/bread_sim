#!/usr/bin/env python3
"""
iPhone Message Extractor
========================
Extracts text message (iMessage / SMS) history from unencrypted iPhone backups
stored on a local PC.

Requirements:
    pip install fpdf2 Pillow

Usage:
    python iphone_message_extractor.py

The GUI will guide you through every step.
"""

import csv
import glob as glob_mod
import hashlib
import os
import platform
import re
import shutil
import sqlite3
import tempfile
import tkinter as tk
from datetime import datetime, timezone
from pathlib import Path
from tkinter import filedialog, messagebox, ttk

try:
    from PIL import Image as PILImage
except ImportError:
    PILImage = None

try:
    from fpdf import FPDF
except ImportError:
    FPDF = None

# ---------------------------------------------------------------------------
# Constants
# ---------------------------------------------------------------------------

# Apple epoch offset: Core Data timestamps are seconds since 2001-01-01
APPLE_EPOCH_OFFSET = 978307200

# Well-known SHA-1 hashes for backup files
SMS_DB_HASH = "3d0d7e5fb2ce288813306e4d4636395e047a3d28"
CONTACTS_DB_HASH = "31bb7ba8914766d4ba40d6dfb6113c8b614be442"

# iMessage color scheme
COLOR_IMESSAGE_BLUE = "#007AFF"
COLOR_IMESSAGE_GREEN = "#34C759"
COLOR_IMESSAGE_BUBBLE_ME = "#007AFF"
COLOR_IMESSAGE_BUBBLE_OTHER = "#E9E9EB"
COLOR_IMESSAGE_TEXT_ME = "#FFFFFF"
COLOR_IMESSAGE_TEXT_OTHER = "#000000"
COLOR_TIMESTAMP = "#8E8E93"
COLOR_SENDER_NAME = "#8E8E93"
COLOR_BG = "#FFFFFF"

# PDF colors (R, G, B)
PDF_BLUE = (0, 122, 255)
PDF_GREEN = (52, 199, 89)
PDF_GRAY_BUBBLE = (233, 233, 235)
PDF_TIMESTAMP_GRAY = (142, 142, 147)


# ---------------------------------------------------------------------------
# Font helpers (emoji / Unicode support)
# ---------------------------------------------------------------------------

def _get_tk_emoji_font():
    """Return a Tkinter-friendly font family that supports emoji on this OS."""
    system = platform.system()
    if system == "Darwin":
        return "Apple Color Emoji"
    elif system == "Windows":
        return "Segoe UI Emoji"
    else:
        # Linux: prefer Noto, fall back to generic sans
        for candidate in ("Noto Color Emoji", "Noto Emoji", "Symbola"):
            # A simple heuristic: check if the font file exists
            for pattern in (
                f"/usr/share/fonts/**/*{candidate.replace(' ', '')}*",
                f"/usr/share/fonts/**/*{candidate.lower().replace(' ', '')}*",
                f"/usr/local/share/fonts/**/*{candidate.replace(' ', '')}*",
            ):
                if glob_mod.glob(pattern, recursive=True):
                    return candidate
        return "sans-serif"


def _get_tk_message_font(size=11):
    """Return a (family, size) tuple suitable for message bubbles with emoji."""
    system = platform.system()
    if system == "Darwin":
        return ("Helvetica", size)
    elif system == "Windows":
        return ("Segoe UI", size)
    else:
        return ("Noto Sans", size)


def _find_unicode_ttf():
    """
    Locate a TrueType font on the system that covers Unicode / emoji.
    Returns the path to a .ttf file, or None.
    """
    system = platform.system()
    candidates = []

    if system == "Windows":
        windir = os.environ.get("WINDIR", r"C:\Windows")
        font_dir = os.path.join(windir, "Fonts")
        candidates = [
            os.path.join(font_dir, "seguiemj.ttf"),   # Segoe UI Emoji
            os.path.join(font_dir, "segoeui.ttf"),     # Segoe UI
            os.path.join(font_dir, "arial.ttf"),
        ]
    elif system == "Darwin":
        candidates = [
            "/System/Library/Fonts/Apple Color Emoji.ttc",
            "/System/Library/Fonts/Helvetica.ttc",
            "/Library/Fonts/Arial Unicode.ttf",
            "/System/Library/Fonts/Supplemental/Arial Unicode.ttf",
        ]
    else:
        search_dirs = ["/usr/share/fonts", "/usr/local/share/fonts"]
        preferred = [
            "NotoSans-Regular.ttf",
            "NotoColorEmoji.ttf",
            "DejaVuSans.ttf",
            "LiberationSans-Regular.ttf",
            "FreeSans.ttf",
        ]
        for sd in search_dirs:
            for pref in preferred:
                for match in glob_mod.glob(
                    os.path.join(sd, "**", pref), recursive=True
                ):
                    candidates.append(match)

    for c in candidates:
        if os.path.isfile(c) and c.lower().endswith((".ttf", ".otf")):
            return c
    return None


def _strip_emoji(text):
    """Remove emoji characters that cannot be rendered by basic fonts."""
    # Remove characters in Supplementary Multilingual Plane and beyond
    # (emoji, symbols, etc.) that basic PDF fonts cannot render.
    emoji_pattern = re.compile(
        "["
        "\U0001F600-\U0001F64F"  # emoticons
        "\U0001F300-\U0001F5FF"  # symbols & pictographs
        "\U0001F680-\U0001F6FF"  # transport & map
        "\U0001F1E0-\U0001F1FF"  # flags
        "\U00002702-\U000027B0"  # dingbats
        "\U000024C2-\U0001F251"
        "\U0001F900-\U0001F9FF"  # supplemental symbols
        "\U0001FA00-\U0001FA6F"  # chess symbols
        "\U0001FA70-\U0001FAFF"  # symbols extended-A
        "\U00002600-\U000026FF"  # misc symbols
        "\U0000FE00-\U0000FE0F"  # variation selectors
        "\U0000200D"             # ZWJ
        "\U00000020\U0000FE0F"   # text presentation
        "]+",
        flags=re.UNICODE,
    )
    return emoji_pattern.sub("", text)


# ---------------------------------------------------------------------------
# Helpers
# ---------------------------------------------------------------------------

def apple_timestamp_to_datetime(ts):
    """Convert an Apple Core Data / NSDate timestamp to a Python datetime."""
    if ts is None:
        return None
    # Some backups use nanoseconds (very large values)
    if ts > 1e15:
        ts = ts / 1e9
    elif ts > 1e12:
        ts = ts / 1e6
    try:
        return datetime.fromtimestamp(ts + APPLE_EPOCH_OFFSET, tz=timezone.utc)
    except (OSError, OverflowError, ValueError):
        return None


def default_backup_dirs():
    """Return a list of common default iPhone backup directories."""
    system = platform.system()
    home = Path.home()
    candidates = []
    if system == "Windows":
        appdata = os.environ.get("APPDATA", "")
        local = os.environ.get("LOCALAPPDATA", "")
        if appdata:
            candidates.append(Path(appdata) / "Apple Computer" / "MobileSync" / "Backup")
        if local:
            candidates.append(Path(local) / "Apple" / "MobileSync" / "Backup")
        # iTunes from Microsoft Store
        candidates.append(home / "Apple" / "MobileSync" / "Backup")
    elif system == "Darwin":
        candidates.append(home / "Library" / "Application Support" / "MobileSync" / "Backup")
    else:
        # Linux – no standard location, user must browse
        pass
    return [str(p) for p in candidates if p.exists()]


def find_backup_folders(base_dir):
    """Return list of (folder_name, full_path) for each backup UDID folder."""
    base = Path(base_dir)
    if not base.is_dir():
        return []
    results = []
    for child in sorted(base.iterdir()):
        if child.is_dir() and len(child.name) >= 20:
            results.append((child.name, str(child)))
    return results


def resolve_file_in_backup(backup_dir, sha1_hash):
    """
    Locate a file in the backup.  Newer backups use Manifest.db; older ones
    store files directly by SHA-1 hash or in 2-character subdirectories.
    """
    backup = Path(backup_dir)

    # Check for 2-char sub-directory layout (iOS 10+)
    subdir_path = backup / sha1_hash[:2] / sha1_hash
    if subdir_path.is_file():
        return str(subdir_path)

    # Flat layout
    flat_path = backup / sha1_hash
    if flat_path.is_file():
        return str(flat_path)

    # Try via Manifest.db
    manifest = backup / "Manifest.db"
    if manifest.is_file():
        try:
            conn = sqlite3.connect(str(manifest))
            cur = conn.cursor()
            cur.execute("SELECT fileID FROM Files WHERE fileID = ?", (sha1_hash,))
            row = cur.fetchone()
            conn.close()
            if row:
                fid = row[0]
                candidate = backup / fid[:2] / fid
                if candidate.is_file():
                    return str(candidate)
        except Exception:
            pass

    return None


def copy_db_to_temp(src_path):
    """Copy a database file to a temp location so we can open it safely."""
    tmp = tempfile.NamedTemporaryFile(suffix=".sqlite", delete=False)
    tmp.close()
    shutil.copy2(src_path, tmp.name)
    return tmp.name


# ---------------------------------------------------------------------------
# Contact resolution
# ---------------------------------------------------------------------------

def load_contacts(backup_dir):
    """
    Load contacts from AddressBook.sqlitedb and return a dict mapping
    phone/email -> display name.
    """
    contacts = {}
    db_path = resolve_file_in_backup(backup_dir, CONTACTS_DB_HASH)
    if not db_path:
        return contacts
    tmp = copy_db_to_temp(db_path)
    try:
        conn = sqlite3.connect(tmp)
        cur = conn.cursor()
        # Build name map  ROWID -> full name
        name_map = {}
        try:
            cur.execute(
                "SELECT ROWID, COALESCE(First, ''), COALESCE(Last, '') "
                "FROM ABPerson"
            )
            for rowid, first, last in cur.fetchall():
                full = f"{first} {last}".strip()
                if full:
                    name_map[rowid] = full
        except Exception:
            pass

        # Map phone numbers and emails to names
        try:
            cur.execute(
                "SELECT record_id, value FROM ABMultiValue "
                "WHERE value IS NOT NULL"
            )
            for record_id, value in cur.fetchall():
                if record_id in name_map:
                    normalized = normalize_identifier(value)
                    contacts[normalized] = name_map[record_id]
        except Exception:
            pass

        conn.close()
    except Exception:
        pass
    finally:
        try:
            os.unlink(tmp)
        except OSError:
            pass
    return contacts


def normalize_identifier(identifier):
    """Normalize a phone number or email for matching."""
    if identifier is None:
        return ""
    identifier = identifier.strip()
    # If it looks like a phone number, keep only digits and take last 10
    digits = re.sub(r"[^\d]", "", identifier)
    if len(digits) >= 7:
        return digits[-10:] if len(digits) >= 10 else digits
    return identifier.lower()


# ---------------------------------------------------------------------------
# Message extraction
# ---------------------------------------------------------------------------

def load_conversations(backup_dir):
    """
    Return a list of conversations:
        [(chat_id, display_name, handle_id_list), ...]
    """
    db_path = resolve_file_in_backup(backup_dir, SMS_DB_HASH)
    if not db_path:
        return []
    tmp = copy_db_to_temp(db_path)
    conversations = []
    try:
        conn = sqlite3.connect(tmp)
        cur = conn.cursor()
        cur.execute(
            "SELECT c.ROWID, c.chat_identifier, c.display_name, "
            "       c.service_name "
            "FROM chat c "
            "ORDER BY c.ROWID"
        )
        for rowid, chat_id, display_name, service in cur.fetchall():
            conversations.append({
                "rowid": rowid,
                "chat_identifier": chat_id or "",
                "display_name": display_name or "",
                "service": service or "",
            })
        conn.close()
    except Exception as e:
        messagebox.showerror("Database Error", str(e))
    finally:
        try:
            os.unlink(tmp)
        except OSError:
            pass
    return conversations


def load_messages(backup_dir, chat_rowid):
    """
    Return all messages for a given chat ROWID, ordered by date.
    Each message dict has: date, text, is_from_me, sender_id, attachments.
    """
    db_path = resolve_file_in_backup(backup_dir, SMS_DB_HASH)
    if not db_path:
        return []
    tmp = copy_db_to_temp(db_path)
    messages = []
    try:
        conn = sqlite3.connect(tmp)
        cur = conn.cursor()

        # Get column names to handle schema variations
        cur.execute("PRAGMA table_info(message)")
        msg_columns = {row[1] for row in cur.fetchall()}

        # Check for message_attachment_join table
        cur.execute(
            "SELECT name FROM sqlite_master WHERE type='table' "
            "AND name='chat_message_join'"
        )
        has_cmj = cur.fetchone() is not None

        if not has_cmj:
            conn.close()
            os.unlink(tmp)
            return []

        # Determine the date column (some backups use date/1e9)
        date_expr = "m.date"

        cur.execute(
            f"SELECT m.ROWID, m.guid, {date_expr}, m.text, m.is_from_me, "
            f"       m.handle_id, "
            f"       COALESCE(h.id, '') as sender_id "
            f"FROM message m "
            f"JOIN chat_message_join cmj ON cmj.message_id = m.ROWID "
            f"LEFT JOIN handle h ON h.ROWID = m.handle_id "
            f"WHERE cmj.chat_id = ? "
            f"ORDER BY m.date ASC",
            (chat_rowid,),
        )
        rows = cur.fetchall()

        # Load attachments
        attachment_map = {}  # message ROWID -> list of attachment info
        try:
            cur.execute(
                "SELECT maj.message_id, a.ROWID, a.filename, a.mime_type, "
                "       a.transfer_name "
                "FROM message_attachment_join maj "
                "JOIN attachment a ON a.ROWID = maj.attachment_id "
                "JOIN chat_message_join cmj ON cmj.message_id = maj.message_id "
                "WHERE cmj.chat_id = ?",
                (chat_rowid,),
            )
            for msg_id, att_id, filename, mime_type, transfer_name in cur.fetchall():
                if msg_id not in attachment_map:
                    attachment_map[msg_id] = []
                attachment_map[msg_id].append({
                    "id": att_id,
                    "filename": filename or "",
                    "mime_type": mime_type or "",
                    "transfer_name": transfer_name or "",
                })
        except Exception:
            pass

        for row in rows:
            msg_rowid, guid, date_val, text, is_from_me, handle_id, sender_id = row
            dt = apple_timestamp_to_datetime(date_val)
            attachments = attachment_map.get(msg_rowid, [])
            messages.append({
                "rowid": msg_rowid,
                "guid": guid,
                "date": dt,
                "text": text or "",
                "is_from_me": bool(is_from_me),
                "handle_id": handle_id,
                "sender_id": sender_id,
                "attachments": attachments,
            })

        conn.close()
    except Exception as e:
        messagebox.showerror("Database Error", str(e))
    finally:
        try:
            os.unlink(tmp)
        except OSError:
            pass
    return messages


def resolve_attachment_path(backup_dir, attachment_info):
    """
    Given an attachment dict, try to find the actual file in the backup.
    Returns the path on disk or None.
    """
    filename = attachment_info.get("filename", "")
    if not filename:
        return None

    # The filename in the DB looks like:
    #   ~/Library/SMS/Attachments/ab/cd/GUID/IMG_1234.JPG
    # We need to compute its SHA-1 hash as stored in the backup.
    # Domain: MediaDomain
    # Relative path: Library/SMS/Attachments/...
    relative = filename.replace("~/", "", 1)
    domain_path = f"MediaDomain-{relative}"

    sha1 = hashlib.sha1(domain_path.encode("utf-8")).hexdigest()
    resolved = resolve_file_in_backup(backup_dir, sha1)
    if resolved:
        return resolved

    # Also try HomeDomain
    domain_path2 = f"HomeDomain-{relative}"
    sha1_2 = hashlib.sha1(domain_path2.encode("utf-8")).hexdigest()
    resolved2 = resolve_file_in_backup(backup_dir, sha1_2)
    if resolved2:
        return resolved2

    # Try via Manifest.db lookup by relativePath
    manifest = Path(backup_dir) / "Manifest.db"
    if manifest.is_file():
        try:
            conn = sqlite3.connect(str(manifest))
            cur = conn.cursor()
            cur.execute(
                "SELECT fileID FROM Files WHERE relativePath = ? OR relativePath = ?",
                (relative, relative.lstrip("/")),
            )
            row = cur.fetchone()
            conn.close()
            if row:
                fid = row[0]
                candidate = Path(backup_dir) / fid[:2] / fid
                if candidate.is_file():
                    return str(candidate)
        except Exception:
            pass

    return None


def extract_image_to_temp(backup_dir, attachment_info):
    """
    Extract an image attachment to a temporary file.
    Returns (temp_path, mime_type) or (None, None).
    """
    src = resolve_attachment_path(backup_dir, attachment_info)
    if not src:
        return None, None
    mime = attachment_info.get("mime_type", "")
    if not mime.startswith("image/"):
        return None, None

    ext = Path(attachment_info.get("transfer_name", "") or src).suffix or ".jpg"
    tmp = tempfile.NamedTemporaryFile(suffix=ext, delete=False)
    tmp.close()
    shutil.copy2(src, tmp.name)
    return tmp.name, mime


# ---------------------------------------------------------------------------
# Export: CSV
# ---------------------------------------------------------------------------

def export_csv(messages, contacts, output_path, owner_name="Me"):
    """Export messages to a CSV file."""
    with open(output_path, "w", newline="", encoding="utf-8") as f:
        writer = csv.writer(f)
        writer.writerow(["Date", "Sender", "Message", "Attachments"])
        for msg in messages:
            dt_str = msg["date"].strftime("%Y-%m-%d %H:%M:%S") if msg["date"] else ""
            if msg["is_from_me"]:
                sender = owner_name
            else:
                norm = normalize_identifier(msg["sender_id"])
                sender = contacts.get(norm, msg["sender_id"])
            att_names = ", ".join(
                a.get("transfer_name", "") or a.get("filename", "")
                for a in msg["attachments"]
            )
            writer.writerow([dt_str, sender, msg["text"], att_names])


# ---------------------------------------------------------------------------
# Export: PDF
# ---------------------------------------------------------------------------

class MessagePDF(FPDF if FPDF else object):
    """Custom PDF class for iMessage-style chat export."""

    def __init__(self, title="Messages"):
        if FPDF is None:
            raise ImportError("fpdf2 is required for PDF export. Install with: pip install fpdf2")
        super().__init__()
        self.title_text = title
        self.set_auto_page_break(auto=True, margin=20)
        self._unicode_font_name = None
        self._setup_unicode_font()

    def _setup_unicode_font(self):
        """Register a Unicode TTF font so emoji and special chars render."""
        ttf_path = _find_unicode_ttf()
        if ttf_path:
            try:
                fname = "UniSans"
                self.add_font(fname, "", ttf_path, uni=True)
                self.add_font(fname, "B", ttf_path, uni=True)
                self.add_font(fname, "I", ttf_path, uni=True)
                self._unicode_font_name = fname
            except Exception:
                self._unicode_font_name = None

    def _font(self, style="", size=10):
        """Set the current font, preferring the Unicode font if available."""
        if self._unicode_font_name:
            self.set_font(self._unicode_font_name, style, size)
        else:
            self.set_font("Helvetica", style, size)

    def safe_text(self, text):
        """Return text safe for the current font (strip emoji if no Unicode font)."""
        if self._unicode_font_name:
            return text
        return _strip_emoji(text)

    def header(self):
        self._font("B", 14)
        self.set_text_color(0, 0, 0)
        self.cell(0, 10, self.title_text, align="C", new_x="LMARGIN", new_y="NEXT")
        self.ln(2)

    def footer(self):
        self.set_y(-15)
        self._font("", 8)
        self.set_text_color(*PDF_TIMESTAMP_GRAY)
        self.cell(0, 10, f"Page {self.page_no()}/{{nb}}", align="C")


def export_pdf(messages, contacts, output_path, backup_dir=None,
               include_images=False, owner_name="Me"):
    """Export messages to a styled PDF."""
    if FPDF is None:
        messagebox.showerror(
            "Missing Dependency",
            "fpdf2 is required for PDF export.\nInstall with: pip install fpdf2"
        )
        return

    pdf = MessagePDF(title="iMessage Conversation")
    pdf.alias_nb_pages()
    pdf.add_page()
    pdf._font("", 10)

    page_width = pdf.w - pdf.l_margin - pdf.r_margin
    bubble_max_width = page_width * 0.65
    temp_images = []

    last_date_str = ""

    for msg in messages:
        # Date separator
        if msg["date"]:
            date_str = msg["date"].strftime("%B %d, %Y")
            if date_str != last_date_str:
                last_date_str = date_str
                pdf.ln(4)
                pdf._font("", 8)
                pdf.set_text_color(*PDF_TIMESTAMP_GRAY)
                pdf.cell(0, 5, date_str, align="C", new_x="LMARGIN", new_y="NEXT")
                pdf.ln(2)

        is_me = msg["is_from_me"]

        # Sender name / timestamp line
        if msg["date"]:
            time_str = msg["date"].strftime("%I:%M %p")
        else:
            time_str = ""

        if is_me:
            sender_label = owner_name
        else:
            norm = normalize_identifier(msg["sender_id"])
            sender_label = contacts.get(norm, msg["sender_id"])

        # Print sender + time
        pdf._font("", 7)
        pdf.set_text_color(*PDF_TIMESTAMP_GRAY)
        label_line = f"{sender_label}  {time_str}"
        if is_me:
            pdf.cell(0, 4, label_line, align="R", new_x="LMARGIN", new_y="NEXT")
        else:
            pdf.cell(0, 4, label_line, align="L", new_x="LMARGIN", new_y="NEXT")
        pdf.ln(1)

        # Message bubble
        text = pdf.safe_text(msg["text"] or "")

        if text:
            pdf._font("", 10)
            # Calculate text width and height
            lines = pdf.multi_cell(
                bubble_max_width - 8, 5, text, split_only=True
            )
            text_height = len(lines) * 5 + 6  # padding top+bottom

            # Check page break
            if pdf.get_y() + text_height + 10 > pdf.h - pdf.b_margin:
                pdf.add_page()

            y_start = pdf.get_y()

            if is_me:
                # Right-aligned blue bubble
                x_bubble = pdf.w - pdf.r_margin - bubble_max_width
                pdf.set_fill_color(*PDF_BLUE)
                pdf.set_text_color(255, 255, 255)
            else:
                # Left-aligned gray bubble
                x_bubble = pdf.l_margin
                pdf.set_fill_color(*PDF_GRAY_BUBBLE)
                pdf.set_text_color(0, 0, 0)

            # Draw rounded-ish bubble (rectangle with fill)
            pdf.rect(x_bubble, y_start, bubble_max_width, text_height, style="F")

            # Print text inside bubble
            pdf.set_xy(x_bubble + 4, y_start + 3)
            pdf.multi_cell(bubble_max_width - 8, 5, text)
            pdf.set_y(y_start + text_height)

        # Attachments / images
        if include_images and backup_dir and msg["attachments"]:
            for att in msg["attachments"]:
                mime = att.get("mime_type", "")
                if mime.startswith("image/"):
                    img_path, _ = extract_image_to_temp(backup_dir, att)
                    if img_path:
                        temp_images.append(img_path)
                        try:
                            # Resize if needed
                            if PILImage:
                                im = PILImage.open(img_path)
                                im.thumbnail((400, 400))
                                im.save(img_path)

                            img_w = min(bubble_max_width, 60)
                            if pdf.get_y() + 50 > pdf.h - pdf.b_margin:
                                pdf.add_page()

                            if is_me:
                                x_img = pdf.w - pdf.r_margin - img_w
                            else:
                                x_img = pdf.l_margin

                            pdf.image(img_path, x=x_img, w=img_w)
                        except Exception:
                            pdf._font("I", 8)
                            pdf.set_text_color(*PDF_TIMESTAMP_GRAY)
                            name = att.get("transfer_name", "image")
                            pdf.cell(0, 5, f"[Attachment: {name}]",
                                     align="R" if is_me else "L",
                                     new_x="LMARGIN", new_y="NEXT")
                else:
                    pdf._font("I", 8)
                    pdf.set_text_color(*PDF_TIMESTAMP_GRAY)
                    name = att.get("transfer_name", att.get("filename", "file"))
                    pdf.cell(0, 5, f"[Attachment: {name}]",
                             align="R" if is_me else "L",
                             new_x="LMARGIN", new_y="NEXT")

        pdf.ln(3)

    pdf.output(output_path)

    # Clean up temp images
    for p in temp_images:
        try:
            os.unlink(p)
        except OSError:
            pass


# ---------------------------------------------------------------------------
# GUI Application
# ---------------------------------------------------------------------------

class iPhoneMessageExtractorApp:
    def __init__(self, root):
        self.root = root
        self.root.title("iPhone Message Extractor")
        self.root.geometry("900x700")
        self.root.minsize(800, 600)

        self.backup_dir = tk.StringVar()
        self.conversations = []
        self.contacts = {}
        self.messages = []
        self.selected_chat = None
        self.include_images = tk.BooleanVar(value=True)
        self.owner_name = tk.StringVar(value="Me")

        # Platform-appropriate fonts for emoji support
        self._msg_font = _get_tk_message_font(11)
        self._meta_font = _get_tk_message_font(8)
        self._date_font = (*_get_tk_message_font(9), "bold")
        self._att_font = (*_get_tk_message_font(9), "italic")

        self._build_gui()

    def _build_gui(self):
        # Main container
        main = ttk.Frame(self.root, padding=10)
        main.pack(fill=tk.BOTH, expand=True)

        # ---- Step 1: Select backup ----
        step1 = ttk.LabelFrame(main, text="Step 1: Select iPhone Backup Folder",
                                padding=10)
        step1.pack(fill=tk.X, pady=(0, 8))

        info1 = ttk.Label(
            step1,
            text=(
                "Browse to the folder containing your unencrypted iPhone backup.\n"
                "On Windows: C:\\Users\\<You>\\AppData\\Roaming\\Apple Computer\\MobileSync\\Backup\\<UDID>\n"
                "On macOS: ~/Library/Application Support/MobileSync/Backup/<UDID>\n"
                "Each backup is stored in a folder named after the device UDID."
            ),
            wraplength=850,
            justify=tk.LEFT,
            foreground="#555555",
        )
        info1.pack(anchor=tk.W, pady=(0, 5))

        path_frame = ttk.Frame(step1)
        path_frame.pack(fill=tk.X)

        ttk.Label(path_frame, text="Backup path:").pack(side=tk.LEFT)
        ttk.Entry(path_frame, textvariable=self.backup_dir, width=60).pack(
            side=tk.LEFT, padx=(5, 5), fill=tk.X, expand=True
        )
        ttk.Button(path_frame, text="Browse...", command=self._browse_backup).pack(
            side=tk.LEFT
        )
        ttk.Button(path_frame, text="Load", command=self._load_backup).pack(
            side=tk.LEFT, padx=(5, 0)
        )

        # Auto-detect button
        defaults = default_backup_dirs()
        if defaults:
            ttk.Button(
                step1,
                text="Auto-Detect Default Location",
                command=lambda: self._auto_detect(defaults),
            ).pack(anchor=tk.W, pady=(5, 0))

        # ---- Step 2: Choose conversation ----
        step2 = ttk.LabelFrame(main, text="Step 2: Select a Conversation",
                                padding=10)
        step2.pack(fill=tk.X, pady=(0, 8))

        info2 = ttk.Label(
            step2,
            text=(
                "After loading the backup, select a conversation from the list below.\n"
                "Conversations are shown by contact name (if available) or phone number/email."
            ),
            wraplength=850,
            justify=tk.LEFT,
            foreground="#555555",
        )
        info2.pack(anchor=tk.W, pady=(0, 5))

        conv_frame = ttk.Frame(step2)
        conv_frame.pack(fill=tk.X)

        self.conv_listbox = tk.Listbox(conv_frame, height=6, width=80,
                                        selectmode=tk.SINGLE)
        conv_scroll = ttk.Scrollbar(conv_frame, orient=tk.VERTICAL,
                                     command=self.conv_listbox.yview)
        self.conv_listbox.configure(yscrollcommand=conv_scroll.set)
        self.conv_listbox.pack(side=tk.LEFT, fill=tk.BOTH, expand=True)
        conv_scroll.pack(side=tk.LEFT, fill=tk.Y)

        ttk.Button(step2, text="Load Messages",
                    command=self._load_messages).pack(anchor=tk.W, pady=(5, 0))

        # ---- Step 3: View & Export ----
        step3 = ttk.LabelFrame(main, text="Step 3: View Messages & Export",
                                padding=10)
        step3.pack(fill=tk.BOTH, expand=True, pady=(0, 8))

        info3 = ttk.Label(
            step3,
            text=(
                "Messages are displayed below in an iMessage-style layout.\n"
                "Your messages appear on the right (blue). Messages from others appear on the left (gray).\n"
                "Use the Export buttons to save as CSV or PDF."
            ),
            wraplength=850,
            justify=tk.LEFT,
            foreground="#555555",
        )
        info3.pack(anchor=tk.W, pady=(0, 5))

        # Options row
        opt_frame = ttk.Frame(step3)
        opt_frame.pack(fill=tk.X, pady=(0, 5))

        ttk.Label(opt_frame, text="Your name:").pack(side=tk.LEFT)
        ttk.Entry(opt_frame, textvariable=self.owner_name, width=15).pack(
            side=tk.LEFT, padx=(5, 15)
        )
        ttk.Checkbutton(opt_frame, text="Include images in export",
                         variable=self.include_images).pack(side=tk.LEFT)

        ttk.Button(opt_frame, text="Export CSV",
                    command=self._export_csv).pack(side=tk.RIGHT, padx=(5, 0))
        ttk.Button(opt_frame, text="Export PDF",
                    command=self._export_pdf).pack(side=tk.RIGHT)

        # Message display area (Canvas for custom rendering)
        msg_container = ttk.Frame(step3)
        msg_container.pack(fill=tk.BOTH, expand=True)

        self.msg_canvas = tk.Canvas(msg_container, bg=COLOR_BG,
                                     highlightthickness=0)
        self.msg_scrollbar = ttk.Scrollbar(msg_container, orient=tk.VERTICAL,
                                            command=self.msg_canvas.yview)
        self.msg_canvas.configure(yscrollcommand=self.msg_scrollbar.set)

        self.msg_scrollbar.pack(side=tk.RIGHT, fill=tk.Y)
        self.msg_canvas.pack(side=tk.LEFT, fill=tk.BOTH, expand=True)

        self.msg_inner = tk.Frame(self.msg_canvas, bg=COLOR_BG)
        self.msg_canvas_window = self.msg_canvas.create_window(
            (0, 0), window=self.msg_inner, anchor=tk.NW
        )

        self.msg_inner.bind("<Configure>", self._on_msg_configure)
        self.msg_canvas.bind("<Configure>", self._on_canvas_configure)

        # Mousewheel scrolling
        self.msg_canvas.bind_all("<MouseWheel>", self._on_mousewheel)
        self.msg_canvas.bind_all("<Button-4>", self._on_mousewheel)
        self.msg_canvas.bind_all("<Button-5>", self._on_mousewheel)

        # Status bar
        self.status_var = tk.StringVar(value="Ready. Select an iPhone backup folder to begin.")
        status_bar = ttk.Label(main, textvariable=self.status_var, relief=tk.SUNKEN,
                                anchor=tk.W, padding=(5, 2))
        status_bar.pack(fill=tk.X)

    # ---- Event handlers ----

    def _on_msg_configure(self, event):
        self.msg_canvas.configure(scrollregion=self.msg_canvas.bbox("all"))

    def _on_canvas_configure(self, event):
        self.msg_canvas.itemconfig(self.msg_canvas_window, width=event.width)

    def _on_mousewheel(self, event):
        if event.num == 4:
            self.msg_canvas.yview_scroll(-1, "units")
        elif event.num == 5:
            self.msg_canvas.yview_scroll(1, "units")
        else:
            self.msg_canvas.yview_scroll(int(-1 * (event.delta / 120)), "units")

    # ---- Actions ----

    def _browse_backup(self):
        d = filedialog.askdirectory(title="Select iPhone Backup Folder")
        if d:
            self.backup_dir.set(d)

    def _auto_detect(self, defaults):
        for d in defaults:
            backups = find_backup_folders(d)
            if backups:
                # If multiple backups, let user pick
                if len(backups) == 1:
                    self.backup_dir.set(backups[0][1])
                    self.status_var.set(f"Auto-detected backup: {backups[0][0]}")
                else:
                    # Show a selection dialog
                    sel = _pick_from_list(
                        self.root,
                        "Multiple Backups Found",
                        "Select a backup:",
                        [f"{name} ({path})" for name, path in backups],
                    )
                    if sel is not None:
                        self.backup_dir.set(backups[sel][1])
                        self.status_var.set(
                            f"Selected backup: {backups[sel][0]}"
                        )
                return
        messagebox.showinfo("Not Found",
                            "No backups found in the default location.\n"
                            "Please browse to the backup folder manually.")

    def _load_backup(self):
        bd = self.backup_dir.get().strip()
        if not bd or not os.path.isdir(bd):
            messagebox.showwarning("Invalid Path",
                                   "Please select a valid backup directory.")
            return

        self.status_var.set("Loading contacts...")
        self.root.update_idletasks()
        self.contacts = load_contacts(bd)

        self.status_var.set("Loading conversations...")
        self.root.update_idletasks()
        self.conversations = load_conversations(bd)

        self.conv_listbox.delete(0, tk.END)
        for conv in self.conversations:
            cid = conv["chat_identifier"]
            # Try to resolve to a contact name
            norm = normalize_identifier(cid)
            name = self.contacts.get(norm, "")
            display = conv["display_name"] or name or cid
            service_tag = f" [{conv['service']}]" if conv["service"] else ""
            if name and name != display:
                line = f"{display} ({cid}){service_tag}"
            elif display != cid:
                line = f"{display} ({cid}){service_tag}"
            else:
                line = f"{cid}{service_tag}"
            self.conv_listbox.insert(tk.END, line)

        self.status_var.set(
            f"Loaded {len(self.conversations)} conversations "
            f"and {len(self.contacts)} contacts."
        )

    def _load_messages(self):
        sel = self.conv_listbox.curselection()
        if not sel:
            messagebox.showinfo("No Selection",
                                "Please select a conversation from the list.")
            return

        idx = sel[0]
        conv = self.conversations[idx]
        self.selected_chat = conv

        self.status_var.set("Loading messages...")
        self.root.update_idletasks()

        bd = self.backup_dir.get().strip()
        self.messages = load_messages(bd, conv["rowid"])

        self.status_var.set(f"Loaded {len(self.messages)} messages. Rendering...")
        self.root.update_idletasks()

        self._render_messages()
        self.status_var.set(
            f"Displaying {len(self.messages)} messages from "
            f"{conv['display_name'] or conv['chat_identifier']}."
        )

    def _render_messages(self):
        """Render messages in the scrollable canvas using iMessage styling."""
        # Clear existing
        for w in self.msg_inner.winfo_children():
            w.destroy()

        canvas_width = self.msg_canvas.winfo_width() or 700
        bubble_max = int(canvas_width * 0.65)
        pad_x = 12
        pad_y = 2

        last_date_str = ""

        for msg in self.messages:
            is_me = msg["is_from_me"]

            # Date separator
            if msg["date"]:
                date_str = msg["date"].strftime("%B %d, %Y")
                if date_str != last_date_str:
                    last_date_str = date_str
                    sep = tk.Label(
                        self.msg_inner, text=date_str,
                        fg=COLOR_TIMESTAMP, bg=COLOR_BG,
                        font=self._date_font,
                    )
                    sep.pack(pady=(10, 4))

            # Container for one message row
            row = tk.Frame(self.msg_inner, bg=COLOR_BG)
            row.pack(fill=tk.X, padx=pad_x, pady=pad_y)

            # Determine sender name
            if is_me:
                sender_label = self.owner_name.get() or "Me"
            else:
                norm = normalize_identifier(msg["sender_id"])
                sender_label = self.contacts.get(norm, msg["sender_id"])

            # Timestamp
            time_str = ""
            if msg["date"]:
                time_str = msg["date"].strftime("%I:%M %p")

            anchor_side = tk.RIGHT if is_me else tk.LEFT

            # Bubble frame
            bubble_frame = tk.Frame(row, bg=COLOR_BG)
            bubble_frame.pack(side=anchor_side, anchor=tk.NE if is_me else tk.NW)

            # Sender + time label with padding below
            meta_text = f"{sender_label}   {time_str}"
            meta_label = tk.Label(
                bubble_frame,
                text=meta_text,
                fg=COLOR_SENDER_NAME,
                bg=COLOR_BG,
                font=self._meta_font,
                anchor=tk.E if is_me else tk.W,
            )
            meta_label.pack(
                fill=tk.X,
                anchor=tk.E if is_me else tk.W,
                padx=(4, 4),
                pady=(2, 3),
            )

            # Message text bubble
            if msg["text"]:
                bg_color = COLOR_IMESSAGE_BUBBLE_ME if is_me else COLOR_IMESSAGE_BUBBLE_OTHER
                fg_color = COLOR_IMESSAGE_TEXT_ME if is_me else COLOR_IMESSAGE_TEXT_OTHER

                text_label = tk.Label(
                    bubble_frame,
                    text=msg["text"],
                    bg=bg_color,
                    fg=fg_color,
                    font=self._msg_font,
                    wraplength=bubble_max,
                    justify=tk.LEFT,
                    padx=12,
                    pady=8,
                    anchor=tk.W,
                )
                text_label.pack(
                    anchor=tk.E if is_me else tk.W,
                    padx=(2, 2),
                    pady=(0, 1),
                )

            # Attachment indicators
            for att in msg["attachments"]:
                att_name = att.get("transfer_name", "") or att.get("filename", "attachment")
                mime = att.get("mime_type", "")
                if mime.startswith("image/"):
                    label_text = f"[Image: {att_name}]"
                else:
                    label_text = f"[Attachment: {att_name}]"
                att_label = tk.Label(
                    bubble_frame,
                    text=label_text,
                    fg="#007AFF",
                    bg=COLOR_BG,
                    font=self._att_font,
                )
                att_label.pack(
                    anchor=tk.E if is_me else tk.W,
                    padx=(6, 6),
                    pady=(1, 1),
                )

        # Scroll to bottom
        self.msg_inner.update_idletasks()
        self.msg_canvas.configure(scrollregion=self.msg_canvas.bbox("all"))
        self.msg_canvas.yview_moveto(1.0)

    def _export_csv(self):
        if not self.messages:
            messagebox.showinfo("No Messages", "Load a conversation first.")
            return
        path = filedialog.asksaveasfilename(
            title="Save CSV",
            defaultextension=".csv",
            filetypes=[("CSV Files", "*.csv"), ("All Files", "*.*")],
        )
        if not path:
            return
        try:
            export_csv(self.messages, self.contacts, path,
                       owner_name=self.owner_name.get() or "Me")
            messagebox.showinfo("Export Complete",
                                f"CSV saved to:\n{path}")
            self.status_var.set(f"Exported CSV: {path}")
        except Exception as e:
            messagebox.showerror("Export Error", str(e))

    def _export_pdf(self):
        if not self.messages:
            messagebox.showinfo("No Messages", "Load a conversation first.")
            return
        if FPDF is None:
            messagebox.showerror(
                "Missing Dependency",
                "fpdf2 is required for PDF export.\n"
                "Install it with:\n  pip install fpdf2"
            )
            return
        path = filedialog.asksaveasfilename(
            title="Save PDF",
            defaultextension=".pdf",
            filetypes=[("PDF Files", "*.pdf"), ("All Files", "*.*")],
        )
        if not path:
            return
        try:
            self.status_var.set("Generating PDF... this may take a moment.")
            self.root.update_idletasks()
            export_pdf(
                self.messages,
                self.contacts,
                path,
                backup_dir=self.backup_dir.get().strip(),
                include_images=self.include_images.get(),
                owner_name=self.owner_name.get() or "Me",
            )
            messagebox.showinfo("Export Complete",
                                f"PDF saved to:\n{path}")
            self.status_var.set(f"Exported PDF: {path}")
        except Exception as e:
            messagebox.showerror("Export Error", str(e))


# ---------------------------------------------------------------------------
# Utility dialogs
# ---------------------------------------------------------------------------

def _pick_from_list(parent, title, label, items):
    """Show a simple selection dialog and return the selected index or None."""
    result = [None]
    dlg = tk.Toplevel(parent)
    dlg.title(title)
    dlg.geometry("500x300")
    dlg.transient(parent)
    dlg.grab_set()

    ttk.Label(dlg, text=label, padding=10).pack(anchor=tk.W)
    lb = tk.Listbox(dlg, height=10)
    for item in items:
        lb.insert(tk.END, item)
    lb.pack(fill=tk.BOTH, expand=True, padx=10)

    def on_ok():
        sel = lb.curselection()
        if sel:
            result[0] = sel[0]
        dlg.destroy()

    ttk.Button(dlg, text="Select", command=on_ok).pack(pady=10)
    parent.wait_window(dlg)
    return result[0]


# ---------------------------------------------------------------------------
# Main
# ---------------------------------------------------------------------------

def main():
    root = tk.Tk()

    # Apply a basic theme
    style = ttk.Style()
    available_themes = style.theme_names()
    for preferred in ("clam", "aqua", "vista", "default"):
        if preferred in available_themes:
            style.theme_use(preferred)
            break

    app = iPhoneMessageExtractorApp(root)
    root.mainloop()


if __name__ == "__main__":
    main()
