# OBK – Offline Bakaláři Komens

[![Latest release](https://img.shields.io/github/v/release/iricigor/OBK?label=release)](https://github.com/iricigor/OBK/releases/latest)
[![Downloads](https://img.shields.io/github/downloads/iricigor/OBK/total?label=downloads)](https://github.com/iricigor/OBK/releases)
[![Release build](https://github.com/iricigor/OBK/actions/workflows/release.yml/badge.svg?branch=main)](https://github.com/iricigor/OBK/actions/workflows/release.yml)
[![Validation](https://github.com/iricigor/OBK/actions/workflows/validate.yml/badge.svg?event=pull_request)](https://github.com/iricigor/OBK/actions/workflows/validate.yml)

[![Download for Windows](https://img.shields.io/badge/Download-Windows%2010%2B-0078D4?style=for-the-badge&logo=windows)](https://github.com/iricigor/OBK/releases)
[![Get Android preview](https://img.shields.io/badge/Get-Android%2010%2B%20preview-3DDC84?style=for-the-badge&logo=android)](docs/ANDROID.md)

OBK downloads your children's **Bakaláři Komens** messages and attachments so
you can read, search, and organize them offline on Windows or Android.

| Windows | Android |
|:--:|:--:|
| ![OBK on Windows, showing a light inbox grouped by date](docs/images/obk-main.png) | ![OBK on Android, showing messages from all children](docs/images/android-light-messages.png) |

<sub>Documentation screenshots use fictional sample data.</sub>

## Contents

- [Features](#features)
- [Install](#install)
- [Getting started](#getting-started)
- [Privacy and security](#privacy-and-security)
- [License](#license)
- [More information](#more-information)

## Features

- [**All children and folders in one place**](docs/features/ACCOUNTS.md) –
  switch between children and schools, refresh the selected child or all children, and browse
  Inbox, Noticeboard, Sent, and Excuses. Both apps offer configurable automatic
  refresh; Android can also check in the background and
  notify you about new messages.
- [**Fast offline reading and organization**](docs/features/ORGANIZE.md) –
  search by subject, text, sender, or date; group and sort messages; follow
  likely related replies.
- [**Messages and attachments offline**](docs/features/OFFLINE.md) – keep
  downloaded content available without a school connection, then open or
  share attachments when needed.
- [**Read-only absences**](docs/features/OFFLINE.md#absences) – see the school's
  daily records and per-subject counters on Windows and Android, online or offline.
- [**Read-only school events**](docs/features/OFFLINE.md#school-events) – see
  your children's upcoming school events, and optionally all of the school's,
  on Windows and Android, online or offline.
- [**Comfortable on desktop and mobile**](docs/features/APPEARANCE.md) –
  light and dark themes, adjustable reading and list sizes, Czech/Ukrainian/
  German/English UI, and automatic Windows updates.

OBK is read-only. It cannot send messages, replies, excuses, or confirmations,
and it never marks a message as read on the school server.

## Install

- **[Windows](docs/WINDOWS.md)** – download and run the installer. The current
  Windows package is unsigned, so Windows may show a warning.
- **[Android preview](docs/ANDROID.md)** – download the APK from Releases or a
  preview workflow. Preview packages use development signing or are otherwise
  not distributed through a trusted store, so Android may show a warning.

See the platform pages before updating: changing from a development-signed
Android preview to a differently signed APK can require uninstalling the
preview and deleting its local archive.

## Getting started

The [user guide](https://iricigor.github.io/OBK/) provides an overview and
Windows/Android walkthroughs for sign-in, every message folder, marks,
accounts, settings and updates, with fictional-data light/dark screenshots.

1. On first start, search for your child's school (or enter its Bakaláři
   address), then sign in with your Komens username and password.
2. Optionally name the child and remember the password so **Refresh** can
   update that account without asking again.
3. Add more children or schools from the child/account controls.
4. Refresh to download new messages for the selected child, or choose
   **All children** to update every child. **Settings > Refresh > Always refresh
   all children** overrides this choice and is off by default.

Automatic refresh can be set to **Off, 15 minutes, 30 minutes, 1 hour, 4 hours,
or 24 hours** in Settings. Windows checks only while running; Android background
timing is approximate. Both require remembered passwords.

Both apps confirm **Login successful** as soon as authentication succeeds.
Messages finish downloading on the sign-in screen. Once attachments start,
**Download attachments in background** opens the reader with completed/total
progress and download details at the bottom. Keep OBK open; closing it or Android
suspending it can interrupt downloads. Pending files are not available offline.

OBK downloads the current school year (September–August). The interface
language defaults to a supported system language and can be changed in the app;
school messages remain in their original language. In a non-Czech interface,
**Translate** opens Google Translate in your browser after confirmation.
Disable the default-enabled button in **Settings > Translate** if you do not
need it. The button and setting are hidden in the Czech interface.

On Android, you can avoid typing a saved Windows password by using **Settings >
Accounts > Transfer to Android** on Windows and **Scan from PC** on the phone.
The encrypted QR transfer is offline and works only while the three-word
confirmation is available in the Windows window.

## Privacy and security

### Privacy

- Your password is stored only when you choose to remember/save it.
- Messages and attachments travel directly between the app and the school's
  Bakaláři server over HTTPS. OBK does not send school data to its developer,
  GitHub, or an OBK cloud service.
- Windows update checks connect to GitHub Releases; Android in-app updates use
  Google Play, separately from school traffic.
- Only when you confirm **Translate**, the message subject and plain text are
  sent to Google Translate through your browser. The text may appear in browser
  history. Long messages instead offer an explicit copy-and-open action for
  manual pasting; other apps may be able to read the clipboard. Translation is
  never automatic and does not change the original archive.
- OBK uses the same interface as the official Bakaláři mobile app. It is not
  an official Bakaláři product, and individual schools can disable that access.

### Security

- Cached messages, attachments, and remembered passwords are encrypted for the
  current Windows account or with Android Keystore-backed protection.
- Some database metadata, including a school address and username, is not
  encrypted. OS-level protection does not stop other software running under
  your account.
- Opening or exporting an attachment creates an unencrypted copy. Open only
  files you trust and remove unnecessary copies.
- Never include passwords or private messages in issue reports.

Windows releases currently remain unsigned while
[SignPath Foundation enrollment](docs/CODE_SIGNING.md) is pending. Android
preview signing and APK verification are described in the
[technical documentation](docs/TECHNICAL.md#android-release-signing).

For storage, encryption, synchronization, and threat-model details, see
[Windows desktop client](docs/TECHNICAL.md#windows-desktop-client) and
[Android preview](docs/TECHNICAL.md#android-preview).

## License

OBK-owned code is available under the [MIT license](LICENSE). Bundled
dependencies retain their own licenses and notices. This license does not grant
rights to Bakaláři software, school data, or API access; the service's applicable
terms still apply. OBK is not affiliated with or endorsed by Bakaláři.

## More information

- [Technical documentation](docs/TECHNICAL.md) – building, storage, security,
  synchronization, Android verification, and release process.
- [Code signing policy](docs/CODE_SIGNING.md) – signing responsibilities and
  release verification.
- [Deferred ideas](DEFERRED_IDEAS.md) – possible future work.
- [Report a problem](https://github.com/iricigor/OBK/issues) – do not include
  passwords or private message content.
