"""Focused regression tests for the guide's publication checks."""

from pathlib import Path
import binascii
import json
import struct
import tempfile
import unittest
import zlib

from check_user_guide import check, REQUIRED_PAGES


def page(content=""):
    return (
        '<!doctype html><html lang="en"><head><title>Guide</title>'
        '<meta name="viewport" content="width=device-width, initial-scale=1">'
        '</head><body>' + content + '</body></html>'
    )


class CheckUserGuideTests(unittest.TestCase):
    def setUp(self):
        temporary = tempfile.TemporaryDirectory()
        self.addCleanup(temporary.cleanup)
        self.root = Path(temporary.name)
        for name in REQUIRED_PAGES:
            self.write(name, page())
        self.inventory([])

    def write(self, name, content):
        (self.root / name).write_text(content, encoding="utf-8")

    def errors(self):
        return check(self.root, required_screens=())[0]

    def inventory(self, screens):
        self.write("captures.json", json.dumps({
            "implementation_base": "a" * 40, "data_policy": "Fictional test data", "screens": screens
        }))

    def capture_pair(self):
        self.inventory([{"id": "windows-inbox", "page": "windows.html#inbox"}])
        self.write("windows.html", page(
            '<h2 id="inbox">Inbox</h2><details data-screen="windows-inbox">'
            '<img src="images/windows-inbox-light.png" alt="Inbox light">'
            '<img src="images/windows-inbox-dark.png" alt="Inbox dark"></details>'))
        (self.root / "images").mkdir()
        def png(value):
            def chunk(kind, data):
                return struct.pack(">I", len(data)) + kind + data + struct.pack(">I", binascii.crc32(kind + data) & 0xffffffff)
            return (b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", 160, 64, 8, 2, 0, 0, 0)) +
                    chunk(b"IDAT", zlib.compress((b"\0" + bytes([value]) * 480) * 64)) + chunk(b"IEND", b""))
        for theme, value in (("light", 255), ("dark", 0)):
            (self.root / f"images/windows-inbox-{theme}.png").write_bytes(png(value))

    def test_relative_navigation_assets_and_fragments_pass(self):
        self.write("index.html", page(
            '<a href="windows.html#install">Windows</a>'
            '<link rel="stylesheet" href="styles.css">'
            '<a href="https://github.com/iricigor/OBK">Source</a>'))
        self.write("windows.html", page('<h1 id="install">Install</h1>'))
        self.write("styles.css", "body { margin: 0; }")
        self.assertEqual([], self.errors())

    def test_deleted_platform_destination_fails(self):
        (self.root / "android.html").unlink()
        self.assertIn("missing required page: android.html", self.errors())

    def test_broken_page_asset_and_fragment_fail(self):
        self.write("index.html", page(
            '<a href="missing.html">Missing page</a><img src="missing.png" alt="">'
            '<a href="windows.html#missing">Missing section</a>'))
        errors = "\n".join(self.errors())
        self.assertIn("missing local target 'missing.html'", errors)
        self.assertIn("missing local target 'missing.png'", errors)
        self.assertIn("missing fragment 'windows.html#missing'", errors)

    def test_links_outside_pages_artifact_fail(self):
        self.write("index.html", page(
            '<a href="/windows.html">Wrong base path</a>'
            '<a href="../TECHNICAL.md">Unpublished document</a>'))
        errors = "\n".join(self.errors())
        self.assertIn("root-relative link", errors)
        self.assertIn("link leaves the published guide", errors)

    def test_duplicate_fragment_and_missing_page_metadata_fail(self):
        self.write("index.html", '<html><body><p id="same"></p><p id="same"></p></body></html>')
        errors = "\n".join(self.errors())
        self.assertIn("duplicate id 'same'", errors)
        for field in ("language", "title", "viewport"):
            self.assertIn(f"missing {field}", errors)

    def test_complete_capture_pair_passes_and_omitted_inventory_screen_fails(self):
        self.capture_pair()
        self.assertEqual([], check(self.root, required_screens=("windows-inbox",))[0])
        self.inventory([])
        self.assertIn("missing required screen 'windows-inbox'",
                      "\n".join(check(self.root, required_screens=("windows-inbox",))[0]))

    def test_capture_requires_both_valid_images_not_identical_theme_copies(self):
        self.capture_pair()
        light = self.root / "images/windows-inbox-light.png"
        dark = self.root / "images/windows-inbox-dark.png"
        dark.write_bytes(light.read_bytes())
        self.assertIn("identical light/dark captures", "\n".join(self.errors()))
        dark.write_bytes(b"not a capture")
        self.assertIn("not a PNG", "\n".join(self.errors()))
        dark.unlink()
        self.assertIn("windows-inbox-dark.png", "\n".join(self.errors()))

    def test_capture_requires_own_topic_gallery_and_accessible_image(self):
        self.capture_pair()
        self.write("windows.html", page('<h2 id="inbox">Inbox</h2>'))
        errors = "\n".join(self.errors())
        self.assertIn("missing matching topic/gallery", errors)
        self.assertIn("nonempty alt text", errors)

    def test_untracked_asset_and_invalid_capture_inventory_fail(self):
        self.capture_pair()
        (self.root / "images/old.png").write_bytes(b"old screenshot")
        self.assertIn("untracked asset 'old.png'", "\n".join(self.errors()))
        self.write("captures.json", "{}")
        self.assertIn("missing implementation commit", "\n".join(self.errors()))

    def test_images_outside_the_matching_gallery_do_not_satisfy_inventory(self):
        self.capture_pair()
        self.write("windows.html", page(
            '<h2 id="inbox">Inbox</h2><details data-screen="windows-inbox"></details>'
            '<img src="images/windows-inbox-light.png" alt="Inbox light">'
            '<img src="images/windows-inbox-dark.png" alt="Inbox dark">'))
        self.assertIn("nonempty alt text in its gallery", "\n".join(self.errors()))

    def test_capture_rejects_corrupt_png_checksum(self):
        self.capture_pair()
        path = self.root / "images/windows-inbox-dark.png"
        data = bytearray(path.read_bytes())
        data[-1] ^= 1
        path.write_bytes(data)
        self.assertIn("PNG checksum mismatch", "\n".join(self.errors()))


if __name__ == "__main__":
    unittest.main()
