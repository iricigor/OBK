# OBK Android preview

[Back to README](../README.md#install)

The Android reader supports sign-in, multiple children, refresh, configurable background
checks with new-message notifications, offline folders and search, and opening or
sharing downloaded attachments. It requires Android 10 or later and is currently
a preview. Notification permission is requested only when you turn on
notifications in **Settings > Scheduled checks**.

Notifications use a monochrome layered-pages/bookmark small icon matching the
app icon; Android supplies its tint. New-message notifications can also show
an account avatar as their larger image. When arrivals belong to one account,
the avatar identifies the child without repeating their name in the arrival text;
summaries for multiple accounts keep child names on each arrival line.

![Android message list in light mode](images/android-light-messages.png)

**Signing in from a Windows PC:** On the sign-in or **Add child** screen, choose
**Get OBK for Windows** for the official download link and transfer instructions.
You can copy the link without internet access. If the account is already saved
on the PC, choose **Scan from PC** instead. Enter the three words from the PC,
review the imported details, and decide whether to remember the password before
signing in. Dismissing the tip leaves scanning, the guide, and manual sign-in
available. **Settings > Windows companion** also lets you scan, open the guide,
or restore the tip.

The scanner shows a corner-bracket guide, a dimmed surround and a subtle moving
line. The guide helps you position the QR; scanning still works across the
whole preview. A green guide and checkmark briefly confirm detection before
the three-word screen opens. This confirms only that an OBK code was detected,
not that the account was unlocked or signed in. The moving line is disabled
when Android animations are turned off, and scanning pauses when you leave
the screen or the app loses focus.

## Image and PDF attachments

Downloaded JPEG and PNG attachments appear automatically inside their
attachment cards below the message text. Previews also appear as an ongoing
download finishes. Use **Open** for full-size viewing or **Share** for other apps.

Previews work offline and do not create decrypted files or start downloads.
Very large or damaged images show a preview-unavailable message without
removing the normal attachment actions.

On Android 11 and later, cached PDFs also preview inside their attachment cards. In Settings,
**PDF previews** selects **First page** (the default) or **Full document**.
Pages fit the message width; scroll to read the full document. Only visible
pages are rendered, without a separate reader or plaintext preview files.
Password-protected, damaged, unsupported, or oversized PDFs show a preview
error while **Open** and **Share** remain available. PDF search, text selection,
and zoom are not included. Other file types are unchanged.
On Android 10, PDF previews are unavailable, but **Open** and **Share** remain
available for downloaded attachments.

## Marks

Choose **Marks** in the drawer.
The compact header has a hamburger menu on the left, a child/avatar selector inside
search, and refresh on the right, matching the message list. Tap the avatar to
choose one child or all children. The language control sits beside sync/status
text in the footer; sync time reflects the oldest available Marks snapshot in
the selected scope. Overview links use theme-aware colors and tighter spacing
while retaining 48 dp touch targets.
Use search and the **Subjects / All marks** switch to browse;
tap an assessment for details. Marks have their own refresh and encrypted
offline snapshots. See [marks behavior and limitations](features/MARKS.md).

In **All marks**, tap the sliders in search to show or hide the desktop-style
**Sort / Group** dropdown row. Messages use the same controls while searching,
with their own supported choices. Dropdown selections apply immediately and
are remembered; the controls stack on narrow screens or with enlarged system
text. Marks keeps its drawer navigation while highlighting active search and
open arrangement options.

Assessment dates and weights have their own full-width metadata line and can
wrap instead of being cut off beside the child/subject. Compact overview gauges
label their direction: **1 (best) to 5 (worst)** for grades, and **100 % (best)
to 0 % (worst)** for percentages. An asterisk on an average means OBK calculated
it rather than receiving that average from the school; the visible legend does
not change original grades or school-provided averages.

In **Settings > Grade estimation**, minus grades are estimated by default:
`1- = 1.50`. Adjust the offset from 0.01 to 0.99 using the field or **− / +**
controls in one compact row. **Configure per child** starts off; turn it on
to see one row per child with its name, switch and offset controls. Turning it
off keeps the child settings but uses shared values. The top-level estimation
switch disables estimation for every child and all subordinate controls;
saved child switches and offsets return when it is enabled again.
Original grades and school averages remain unchanged.

## Absences

Choose **Absences** in the drawer. Like Messages and Marks, the header has a
hamburger menu, child/avatar selector inside search, and refresh. Detail screens
still use back navigation. The footer has sync status, language and **?** help;
the sync time reflects the oldest available Absences snapshot in the selected
child scope. Individual child sections still show download/permission warnings.

Switch between **Date** and **Subjects**. Search matches displayed dates (including
month names when grouped by month) or subject names in the active view. Searching
within a month shows only matching days and their combined counters.
In Subjects, **Hide subjects with zero absences** starts unchecked, stays set
when switching views, and does not change overall totals. Search and this filter
also survive a language change; they reset when opening a new Absences page.

Expand a row to see its counters. **All counters** / **Nonzero counters only**
sits inline with the badges, wrapping as needed without a divider or dedicated
button row. Controls retain 48 dp touch targets.

## Events

Choose **Events** in the drawer. Like Absences, the header has a hamburger
menu, child/avatar selector inside search, and refresh; the footer shows when
events were last downloaded. **Show all school events** and **Show past
events** sit on one row below the search; the info button explains which events
concern the child. Month headings group the rows, which show the title, event
type icon, teacher abbreviations or initials, weekday and date, time or
**All day**, and a date counter for events with several dates. Tap a row to
open its details; **Add to calendar** opens the Android calendar with the
selected date and event details prefilled for review. OBK does not add the event
without confirmation. All-day exports preserve the school's calendar dates;
timed events preserve their original instants. Search also matches the displayed
teacher abbreviations or initials. Back returns to the agenda. The options and search
survive a language change and reset when opening a new Events page.
See [school events](features/OFFLINE.md#school-events) for what is shown.

## Help and feedback

### Compact Settings

Settings uses the sidebar's compact tinted groups and accent rails.
**Reading**, **Children & sync**, and **Application** start collapsed; tap a
group to open it and close the other groups. Headers show current choices and
the installed version. Application retains an update-available dot while
collapsed. All existing preferences and actions remain available.

Reading keeps segmented choices beside their labels, with info buttons aligned
at the right; narrow/enlarged-text layouts place the choices below the label.
The automatic refresh interval, selected value and info button share one row.
Application keeps its relaxed spacing, with consistent full-width action
buttons and section headings.

Appearance, reading, translation, refresh, grade-estimation and companion
explanations are behind **info** buttons. Disabled notification rows still
show their prerequisites inline. Choices apply immediately and are saved on
this device; expanding/collapsing a group does not change them.

Tap **?** at the bottom right of the app, beside the language control.
The menu opens above the bottom bar, not in Android's system navigation bar.
**Get help** opens the [Android user guide](https://iricigor.github.io/OBK/android.html);
**Submit feedback / issue** opens GitHub's new-issue page in your external
browser. Tap outside the menu or press Back to dismiss it.

The help button has a 48 dp touch target and does not narrow the search field.
These links require an internet connection; they do not send school messages
or credentials. Never include private message content or passwords in feedback.
If no browser can open a link, OBK shows an error and leaves the reader usable.

## Google Play updates

In **Settings > About**, tap **Google Play** to open the
[OBK listing](https://play.google.com/store/apps/details?id=online.igor.iric.obk)
in Google Play or an external browser. The link does not enroll you in internal
testing or grant access: use the approved Google account and join through the
track's opt-in link first. The existing GitHub repository link remains available.
If no app can open either link, OBK shows an error.

OBK also checks Play when returning to the app, without starting an update.
When Play confirms an eligible flexible update, an orange dot appears beside
**Settings** in the sidebar and **Check for updates** inside Settings. Opening
Settings or declining consent does not clear the dots; starting the download
or a later successful check clearing eligibility does. A failed check does not
invent availability or clear a previously confirmed indicator.

In **Settings > App updates**, tap **Check for updates** to ask Google Play
whether it offers an update to your account and device. If a flexible update
is eligible, Play asks for consent. You can decline or keep reading while it
downloads. Once downloaded, **Restart to update** appears in Settings and in
an app-wide message; tap it when ready. Returning to OBK recovers a pending
installation prompt, including after the app was closed.

**You're up to date** means Play explicitly confirmed that no update is
available. Cancellation, an unavailable Play flow and check/download/install
failures have separate messages. A sideloaded or otherwise ineligible install
may not support Play's flow. OBK does not detect the installation source,
download APKs from GitHub, request permission to install unknown apps, or
fall back to another installer. Manual APK installation remains possible.

Play Console setup and rollout remain in
[#115](https://github.com/iricigor/OBK/issues/115). Verification requires a
Play-installed internal-test build and a higher version code offered to the
same tester account, with accounts and local archives preserved after updating.
The release workflow automatically rolls out each new release to all approved
internal testers, without manual rollout approval. Google processing or review
can delay availability. Join using the approved Play Store account and use the
track's opt-in link; internal-only apps are not discoverable through public
search. Production is not published automatically; see
[Play release automation](TECHNICAL.md#google-play-internal-release-automation).

## Install a release APK

1. Open the [latest release](https://github.com/iricigor/OBK/releases/latest)
   on the phone and download `OBK-<version>-android.apk`. During a compatibility
   recovery window, this may be the explicitly labeled 1.0 recovery bridge;
   newer normal releases remain on the [Releases page](https://github.com/iricigor/OBK/releases).
2. Open the downloaded APK. If Android asks, allow installation from that
   browser or file manager for this one installation.
3. Review the warning and confirm installation.

> **Preview signing:** Android preview APKs are development-signed, not signed
> by a trusted public app-store/release identity. Android may block them or show
> an unknown-app warning. Download only from the official repository; do not
> grant installation access to untrusted download sources generally.

**Switching from v1.1.63 or earlier:** The new Android package
(`online.igor.iric.obk`) installs alongside the old one (`cz.obk.reader`).
Download the new APK directly rather than using the old app's updater. In the
new app, choose **Scan from PC** and sign in for each account, sync, then
reapply your settings. Your old local archive and read status are not copied.
Keep the old app until you no longer need its archive; turn off its scheduled
checks to avoid duplicate notifications.

After the switch, manually install a newer compatible release APK over the
existing release app to keep accounts and offline archives. Android enforces
package, version-code and signing compatibility. The in-app update button
uses Google Play, not GitHub APK releases. Play App Signing may use a different
signing key from GitHub APKs; do not assume these channels can update each other.

Release assets also include `OBK-<version>-android.aab` and its separate
`ANDROID-AAB-SHA256SUMS.txt`. The AAB is for Play Console upload, not direct
installation on a phone. Its availability does not mean OBK is distributed on
Google Play; invite-only Play setup remains tracked in
[#115](https://github.com/iricigor/OBK/issues/115).

Older **1.0** readers only recognize 1.0 release tags. When a 1.1 release is
latest, they report **Could not check for updates**; retrying does not repair
that version restriction. During an explicitly announced recovery window,
**Settings > Check for updates** can instead offer a signed **1.0 recovery
bridge**. Install it over the existing app, then check again to receive a newer
normal release when one with a higher build ID is available.

Those older readers' fixed updater reads the stable release list independently of GitHub's
single latest-release slot and accepts future numeric major/minor versions.
It still verifies trusted download URLs, checksums, package identity,
increasing build IDs and signing compatibility.

The **v1.0.60** recovery bridge ran on 30 November 2026 and has closed; see
[#125](https://github.com/iricigor/OBK/issues/125). Readers still on 1.0 now
need the manual in-place APK installation above. Readers on v1.0.60 already
have the legacy fixed updater. That does not migrate `cz.obk.reader` to the new
package ID. Never uninstall or reset the archive merely to update.

## Install a preview workflow artifact

Development-signed APKs from [Android preview runs](../.github/workflows/android-build.yml)
are intended for device verification, not production use. Installing a preview
built with a different key may require uninstalling the previous preview, which
deletes that preview's local archive and encryption key.

Do not uninstall a stable release merely to update it. If you move from a
development-signed preview to a release, first expect to set up accounts again
unless Android accepts the APK's signing identity as unchanged.

See [Android build and verification](TECHNICAL.md#android-preview) for
maintainer setup and [release signing](TECHNICAL.md#android-release-signing)
for stable distribution details.
