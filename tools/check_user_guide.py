"""Check the static guide's stable routes and local links before publication."""

from html.parser import HTMLParser
import binascii
import json
from pathlib import Path
import re
import struct
import sys
from urllib.parse import unquote, urlsplit
import zlib


DEFAULT_ROOT = Path(__file__).resolve().parents[1] / "docs" / "user-guide"
REQUIRED_PAGES = ("index.html", "windows.html", "android.html", "coverage.html")
REQUIRED_SCREENS = tuple("""
windows-inbox windows-noticeboard windows-sent windows-excuses windows-message
windows-search windows-grouping windows-sign-in-accounts windows-sign-in-school
windows-sign-in-manual windows-sign-in-credentials windows-download-sign-in
windows-download-reader windows-account-rename windows-account-password windows-transfer
windows-marks-subjects windows-marks-recent windows-marks-subject windows-marks-assessment
windows-settings windows-settings-appearance windows-settings-refresh windows-settings-accounts
windows-settings-about windows-update-menu windows-help
android-drawer android-account-picker android-inbox android-noticeboard android-sent
android-excuses android-search android-message android-sign-in-school android-sign-in-manual
android-sign-in-credentials android-download-sign-in android-download-reader android-accounts
android-account-forget android-scan android-unlock android-marks-subjects android-marks-recent
android-marks-subject android-marks-assessment android-marks-password android-settings-appearance
android-settings-checks android-settings-updates android-help
""".split())


class Page(HTMLParser):
    def __init__(self):
        super().__init__()
        self.links = []
        self.ids = set()
        self.errors = []
        self.language = False
        self.title = False
        self.viewport = False
        self.screens = set()
        self.gallery_images = {}
        self.details = []

    def handle_starttag(self, tag, attrs):
        attrs = dict(attrs)
        if tag == "html":
            self.language = bool(attrs.get("lang"))
        if tag == "title":
            self.title = True
        if tag == "meta" and attrs.get("name") == "viewport":
            self.viewport = bool(attrs.get("content"))
        if identifier := attrs.get("id"):
            if identifier in self.ids:
                self.errors.append(f"duplicate id '{identifier}'")
            self.ids.add(identifier)
        if screen := attrs.get("data-screen"):
            if tag != "details":
                self.errors.append(f"screen gallery '{screen}' must be a details disclosure")
            if screen in self.screens:
                self.errors.append(f"duplicate screen gallery '{screen}'")
            self.screens.add(screen)
            self.gallery_images[screen] = {}
        if tag == "details":
            self.details.append(attrs.get("data-screen"))
        if tag == "img":
            if screen := next((screen for screen in reversed(self.details) if screen), None):
                self.gallery_images[screen][attrs.get("src", "")] = attrs.get("alt", "")
        for attribute in ("href", "src"):
            if attribute in attrs:
                self.links.append(attrs[attribute] or "")

    def handle_startendtag(self, tag, attrs):
        self.handle_starttag(tag, attrs)

    def handle_endtag(self, tag):
        if tag == "details" and self.details:
            self.details.pop()


def png_pixels(path):
    """Validate native 8-bit RGB/RGBA capture structure, checksums and raster size."""
    data = path.read_bytes()
    if not data.startswith(b"\x89PNG\r\n\x1a\n"):
        raise ValueError("not a PNG")
    offset, compressed, dimensions = 8, bytearray(), None
    ended = False
    while offset < len(data):
        if offset + 12 > len(data):
            raise ValueError("truncated PNG chunk")
        size = struct.unpack(">I", data[offset:offset + 4])[0]
        kind = data[offset + 4:offset + 8]
        end = offset + 12 + size
        if end > len(data):
            raise ValueError("truncated PNG data")
        body = data[offset + 8:offset + 8 + size]
        checksum = struct.unpack(">I", data[end - 4:end])[0]
        if binascii.crc32(kind + body) & 0xffffffff != checksum:
            raise ValueError("PNG checksum mismatch")
        if kind == b"IHDR":
            if dimensions is not None or offset != 8 or size != 13:
                raise ValueError("invalid PNG header")
            width, height, depth, color, compression, filtering, interlace = struct.unpack(">IIBBBBB", body)
            if width < 160 or height < 64 or depth != 8 or color not in (2, 6) or any((compression, filtering, interlace)):
                raise ValueError("capture must be a non-interlaced RGB/RGBA screen, at least 160 by 64")
            dimensions = (width, height, 3 if color == 2 else 4)
        elif kind == b"IDAT":
            compressed.extend(body)
        elif kind == b"IEND":
            ended = size == 0 and end == len(data)
            break
        offset = end
    if dimensions is None or not compressed or not ended:
        raise ValueError("incomplete PNG")
    raster = zlib.decompress(compressed)
    width, height, channels = dimensions
    if len(raster) != height * (width * channels + 1):
        raise ValueError("invalid PNG raster size")
    if any(value > 4 for value in raster[::width * channels + 1]):
        raise ValueError("invalid PNG row filter")
    return raster


def check_captures(root, pages, required_screens):
    errors = []
    try:
        inventory = json.loads((root / "captures.json").read_text(encoding="utf-8"))
    except (OSError, ValueError) as error:
        return [f"capture inventory: {error}"]
    if not isinstance(inventory, dict) or not re.fullmatch(r"[0-9a-f]{40}", str(inventory.get("implementation_base", ""))):
        return ["capture inventory: missing implementation commit"]
    if not inventory.get("data_policy") or not isinstance(inventory.get("screens"), list):
        return ["capture inventory: missing data policy or screen list"]
    seen = set()
    for screen in inventory["screens"]:
        if not isinstance(screen, dict) or not re.fullmatch(r"(windows|android)-[a-z-]+", str(screen.get("id", ""))):
            errors.append("capture inventory: invalid screen entry")
            continue
        identifier = screen["id"]
        if identifier in seen:
            errors.append(f"capture inventory: duplicate screen '{identifier}'")
        seen.add(identifier)
        url = urlsplit(str(screen.get("page", "")))
        target = (root / url.path).resolve()
        page = pages.get(target)
        if (url.scheme or url.netloc or not url.fragment or not target.is_relative_to(root) or
                page is None or url.fragment not in page.ids or identifier not in page.screens):
            errors.append(f"{identifier}: missing matching topic/gallery")
        pixels = []
        for theme in ("light", "dark"):
            asset = f"images/{identifier}-{theme}.png"
            if page is None or not page.gallery_images.get(identifier, {}).get(asset, "").strip():
                errors.append(f"{identifier}: {theme} capture must appear with nonempty alt text in its gallery")
            try:
                pixels.append(png_pixels(root / asset))
            except (OSError, ValueError, struct.error, zlib.error) as error:
                errors.append(f"{asset}: {error}")
        if len(pixels) == 2 and pixels[0] == pixels[1]:
            errors.append(f"{identifier}: identical light/dark captures")
    for identifier in sorted(set(required_screens) - seen):
        errors.append(f"capture inventory: missing required screen '{identifier}'")
    galleries = {identifier for page in pages.values() for identifier in page.screens}
    for identifier in sorted(galleries - seen):
        errors.append(f"capture inventory: undocumented gallery '{identifier}'")
    expected = {f"{identifier}-{theme}.png" for identifier in seen for theme in ("light", "dark")}
    for path in sorted((root / "images").glob("*")):
        if path.name not in expected:
            errors.append(f"capture inventory: untracked asset '{path.name}'")
    return errors


def check(root=DEFAULT_ROOT, required_screens=REQUIRED_SCREENS):
    root = root.resolve()
    errors = []
    for name in REQUIRED_PAGES:
        if not (root / name).is_file():
            errors.append(f"missing required page: {name}")

    pages = {}
    for path in sorted(root.rglob("*.html")):
        page = Page()
        page.feed(path.read_text(encoding="utf-8"))
        pages[path] = page
        name = path.relative_to(root).as_posix()
        for error in page.errors:
            errors.append(f"{name}: {error}")
        for label, present in (("language", page.language), ("title", page.title),
                               ("viewport", page.viewport)):
            if not present:
                errors.append(f"{name}: missing {label}")

    for path, page in pages.items():
        name = path.relative_to(root).as_posix()
        for link in page.links:
            if not link:
                errors.append(f"{name}: empty link")
                continue
            url = urlsplit(link)
            if url.scheme or url.netloc:
                if url.scheme not in ("https", "mailto", "tel"):
                    errors.append(f"{name}: unsupported external link '{link}'")
                continue
            if url.path.startswith("/"):
                errors.append(f"{name}: root-relative link breaks the Pages base path: '{link}'")
                continue
            target = (path.parent / unquote(url.path)).resolve() if url.path else path
            if not target.is_relative_to(root):
                errors.append(f"{name}: link leaves the published guide: '{link}'")
                continue
            if target.is_dir():
                target /= "index.html"
            if not target.is_file():
                errors.append(f"{name}: missing local target '{link}'")
            elif url.fragment and target in pages and unquote(url.fragment) not in pages[target].ids:
                errors.append(f"{name}: missing fragment '{link}'")
    errors.extend(check_captures(root, pages, required_screens))
    return errors, f"Checked {len(pages)} guide pages and capture inventory."


if __name__ == "__main__":
    errors, summary = check(Path(sys.argv[1]) if len(sys.argv) > 1 else DEFAULT_ROOT)
    print(summary)
    for error in errors:
        print(error, file=sys.stderr)
    sys.exit(bool(errors))
