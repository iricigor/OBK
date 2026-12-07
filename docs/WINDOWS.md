# OBK on Windows

[Back to README](../README.md#install)

To use a saved Windows sign-in on your phone, open **Settings > Accounts >
Transfer to Android** on the PC. On Android choose **Scan from PC** on the
sign-in screen or under **Settings > Windows companion**. Scan the QR code,
enter the three words shown on the PC, and review the details before signing in.
This transfers one account's sign-in; it does not sync archives or pair devices.

In **Settings > About**, choose **Android companion app** to open the
[Android companion guide](https://iricigor.github.io/OBK/android.html) in your
browser. It includes the Google Play link and explains tester access.

## Install

1. Open [Releases](https://github.com/iricigor/OBK/releases) and choose the newest
   normal Windows/Android release, not an Android-only recovery bridge.
2. Download `OBK-<version>-windows-x64-setup.exe`.
3. Run the installer and start **OBK** from the Start menu. Administrator
   rights and a separate .NET installation are not normally required.

OBK checks for updates while it runs and offers **Update and restart** when a
newer version is ready.

During a temporary Android 1.0 recovery window, GitHub's **latest** slot is
reserved for an Android bridge. Windows automatic update discovery pauses
until that window closes; newer Windows installers remain available manually
from the normal releases above.

> **Unsigned package:** current Windows releases are not yet code-signed.
> SmartScreen or Windows may warn that the publisher is unknown. Download only
> from the official repository's Releases page, and check the published
> checksums and signing status before approving installation.

![OBK on Windows in light mode](images/obk-main.png)

## Image and PDF attachments

Downloaded JPEG and PNG attachments appear automatically as previews below
the message text, including when an ongoing download finishes. The compact
attachment strip stays above the text; **Show more** does not hide the lower
image previews. Hover over an image, or focus its controls with Tab, to reveal
**Open**, **Save as**, and an expand/restore button inside the image. Expand
fills the reading pane's width when the image has enough resolution and is
not already full-width; restore returns to the bounded preview. Use **Open**
for full-size external viewing or **Save as** to keep a copy.

Previews work offline and do not create decrypted files or start downloads.
Very large or damaged images show a preview-unavailable message; their normal
attachment actions remain available.

Cached PDFs also preview below the text. In Settings, **PDF previews** selects
**First page** (the default) or **Full document**. Pages fit the message width;
scroll to read the full document. Only visible pages are rendered, with no
separate reader screen or preview files on disk. Hover over a PDF page, or
focus its controls with Tab, to reveal **Open** and **Save as** buttons, just
like image previews. Password-protected, damaged,
unsupported, or oversized PDFs show a preview error; **Open** and **Save as**
remain available. PDF search, text selection, and zoom are not included.
Other file types are unchanged.

## Marks

Choose **Marks** in navigation.
Choose **Subjects** or **All marks**, filter by child, and open an assessment
for details. Refresh marks separately from messages; successful snapshots are
available offline. See [marks behavior and limitations](features/MARKS.md).

In **Settings > Grade estimation**, minus grades are estimated by default:
`1- = 1.50`. Adjust the offset from 0.01 to 0.99 using the field or **− / +**
controls in one compact row. **Configure per child** is off by default;
turn it on to see one row per child with its name, switch and offset controls.
Turning it off retains their settings and uses the shared values again.
The top-level estimation switch disables estimation for every child and all
subordinate controls without discarding their saved settings.
Original grades and school averages remain unchanged.

## Refresh

The icon-and-label **Refresh** button is on the
right side of the application title bar, before the existing language and
theme controls. Neither the message nor subject list has a separate Refresh
button. Select a message folder to refresh messages, or **Marks** to refresh
marks, for the selected child or **All children** scope. The icon spins and
the label changes while syncing; Refresh is disabled while another operation
is busy. Refresh results and errors remain in the status bar.

Message counts are at the top-right of the folder header, beside its title;
search shows matching and total messages. New-message and All children details
remain below the title. The total saved assessments for the selected child
scope appears at the top-right beside the Marks title, without a child-name or
current-period subtitle. Searching or switching Marks tabs does not change
that total.

## Help and feedback

Select **?** at the bottom right of the main window, beside the version
indicator. The menu opens above the button: **Get help** opens the
[Windows user guide](https://iricigor.github.io/OBK/windows.html), and
**Submit feedback / issue** opens GitHub's new-issue page in your external
browser. The button also works with Tab and Enter or Space; use the arrow
keys to choose an action and Escape to dismiss the menu.

These links require an internet connection; they do not send school messages
or credentials. Never include private message content or passwords in feedback.
Browser-launch failures appear in OBK's status bar.

## Preview and source builds

The Actions [Windows workflow](../.github/workflows/windows-build.yml) produces
installer artifacts for pull-request verification. Source builds and packaging
instructions are in the
[technical documentation](TECHNICAL.md#windows-installer-and-releases).

Windows requires Windows 10 or later. To remove the app, uninstall **OBK** from
Windows **Apps > Installed apps**.
