"""Checks for reproducible, matching application icon assets."""

from pathlib import Path
import tempfile
import unittest
from unittest.mock import patch

from PIL import Image

import make_app_icon


class ApplicationIconTests(unittest.TestCase):
    def test_small_icons_have_distinct_pages_and_a_visible_bookmark_notch(self):
        for size in (16, 20, 24, 32):
            with self.subTest(size=size):
                image = make_app_icon.render(size)
                self.assertEqual({make_app_icon.BLUE, make_app_icon.PAPER, make_app_icon.PAPER_BORDER,
                                  make_app_icon.TEAL, (0, 0, 0, 0)},
                                 {color for count, color in image.getcolors()})
                self.assertEqual(make_app_icon.BLUE, image.getpixel((round(size * 0.18), size // 2)))
                self.assertEqual(make_app_icon.PAPER, image.getpixel((round(size * 0.75), size // 2)))
                self.assertEqual(make_app_icon.TEAL, image.getpixel((round(size * 0.45), round(size * 0.40))))
                notch_y = round(size * 0.63)
                self.assertEqual(make_app_icon.PAPER, image.getpixel((round(size * 0.45), notch_y)))
                for x in (round(size * 0.35), round(size * 0.55)):
                    self.assertEqual(make_app_icon.TEAL, image.getpixel((x, notch_y)))
                self.assertEqual(0, image.getpixel((0, 0))[3])

    def test_paper_outline_is_visible_against_a_light_background(self):
        for size in make_app_icon.SIZES:
            with self.subTest(size=size):
                image = make_app_icon.render(size)
                y = size // 2
                edge = max(x for x in range(size) if image.getpixel((x, y))[3] > 128)
                light = Image.new("RGBA", image.size, (255, 255, 255, 255))
                light.alpha_composite(image)
                channels = [value / 255 for value in light.getpixel((edge, y))[:3]]
                linear = [value / 12.92 if value <= 0.04045
                          else ((value + 0.055) / 1.055) ** 2.4 for value in channels]
                luminance = sum(value * weight for value, weight in zip(linear, (0.2126, 0.7152, 0.0722)))
                self.assertGreaterEqual(1.05 / (luminance + 0.05), 1.5)

    def test_bookmark_is_left_of_the_front_page_center_at_every_windows_size(self):
        for size in make_app_icon.SIZES:
            with self.subTest(size=size):
                image = make_app_icon.render(size)
                teal_x = [
                    x for y in range(size) for x in range(size)
                    for r, g, b, alpha in [image.getpixel((x, y))]
                    if alpha > 200 and g > r * 2 and g > b * 0.85 and b > r * 2
                ]
                self.assertTrue(teal_x)
                self.assertLess(sum(teal_x) / len(teal_x), size * 0.58)

    def test_generated_assets_match_their_rendered_frames(self):
        with tempfile.TemporaryDirectory() as directory:
            ico = Path(directory) / "windows" / "OBK.ico"
            png = Path(directory) / "android" / "obk.png"
            with patch.object(make_app_icon, "OUTPUT", ico), patch.object(make_app_icon, "ANDROID_OUTPUT", png):
                make_app_icon.main()
            with Image.open(ico) as windows:
                self.assertEqual({(size, size) for size in make_app_icon.SIZES}, windows.ico.sizes())
                for size in make_app_icon.SIZES:
                    with self.subTest(size=size):
                        self.assertEqual(make_app_icon.render(size).tobytes(),
                                         windows.ico.getimage((size, size)).convert("RGBA").tobytes())
            with Image.open(png) as android:
                self.assertEqual((512, 512), android.size)
                self.assertEqual(make_app_icon.render_android().tobytes(), android.convert("RGBA").tobytes())
            before = (ico.read_bytes(), png.read_bytes())
            with patch.object(make_app_icon, "OUTPUT", ico), patch.object(make_app_icon, "ANDROID_OUTPUT", png):
                make_app_icon.main()
            self.assertEqual(before, (ico.read_bytes(), png.read_bytes()))

    def test_android_artwork_is_not_clipped_by_a_circular_launcher_mask(self):
        image = make_app_icon.render_android()
        for y in range(image.height):
            for x in range(image.width):
                r, g, b, alpha = image.getpixel((x, y))
                if alpha > 0:
                    self.assertLess((x - 255.5) ** 2 + (y - 255.5) ** 2, (512 / 3) ** 2)


if __name__ == "__main__":
    unittest.main()
