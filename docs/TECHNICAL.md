# OBK technical documentation

Developer, maintainer, and security details for OBK (Offline Bakaláři Komens).
For an overview and installation, see the [README](../README.md). Potential
future work and its prerequisites are recorded in [Deferred ideas](../DEFERRED_IDEAS.md).

## GitHub Pages user guide

The guide is a dependency-free static HTML/CSS site in `docs\user-guide`.
The overview and stable Windows/Android start pages link to platform topics
for sign-in/accounts, all message folders, marks, and settings/help.
`coverage.html` is the reviewed-screen inventory entry point;
`captures.json` records the implementation base and individual capture/topic
mapping. Each gallery has actual light/dark native captures using isolated
fictional data. No app build or site-generation step is needed to preview it.

Stable public destinations:

- Overview: <https://iricigor.github.io/OBK/>
- Windows start: <https://iricigor.github.io/OBK/windows.html>
- Android start: <https://iricigor.github.io/OBK/android.html>

Keep these destinations when adding further guide pages: the app's
help menus use the platform URLs. Use relative paths for guide navigation and
assets so they work under the `/OBK/` Pages prefix. Links to source documents
outside the published guide must use their GitHub URLs.

Run the focused checks from the repository root with Python 3.10 or later:

```powershell
python -m unittest discover -s .\tools -p "test_check_user_guide.py"
python .\tools\check_user_guide.py
```

Preview locally:

```powershell
python -m http.server 8765 --bind 127.0.0.1 --directory .\docs
```

Open <http://127.0.0.1:8765/user-guide/>. Navigate to both platform pages, check
a narrow phone-sized viewport and keyboard navigation, and switch the browser
or OS light/dark preference. The site follows that preference without scripts,
external fonts, or analytics. The local preview also exercises navigation from
a subdirectory rather than only the server root.

In repository **Settings > Pages**, set **Source** to **GitHub Actions**.
The `User guide` workflow validates required routes, local pages/assets,
fragments, page metadata, the required screen inventory, accessible image
references, native PNG integrity and distinct light/dark pairs on
guide-related PRs. Assets not listed in the capture inventory are rejected. It uploads only
`docs\user-guide`, and deploys only after a matching push to `main` (or a manual
run selected on `main`). PRs and manual runs on other branches cannot publish.
The deploy job alone has `pages: write` and `id-token: write`; action versions
are pinned to commit hashes. No deployment secret is required.

Selecting GitHub Actions as the source does not itself publish a site. The
first publication needs the workflow on `main` and a successful deployment.
After deployment, verify the workflow's URL and all three public routes before
treating live publication as complete. The checker does not fetch external
URLs, so release and source-document links also need a manual review.

## Attachment previews

Windows and Android automatically preview cached `.jpg`, `.jpeg` and `.png`
attachments below message text. Windows keeps its compact attachment strip
above the text; the lower preview cards are independent of **Show more**.
Windows image actions appear in an overlay on hover or keyboard focus.
Its expand/restore control removes the display-height cap to fill reader width
only when the cached thumbnail has sufficient pixels, without decoding again.
Resize recalculates availability; small/already full-width images have no
expand button. Failed previews retain visible fallback Open/Save actions.
Android uses its existing attachment cards. Opening a message does not fetch
missing attachments or remote HTML images. Existing download progress updates
the previews when files become available.

`LocalStore.ReadAttachment` shares chunk-order, length and SHA-256 verification
with export, but returns bounded in-memory bytes without creating plaintext
files. Account URL, username and attachment ID scope every read.
`AttachmentPreview` allows only JPEG/PNG filenames and signatures. Native
decoders also verify the format and dimensions before allocating preview
pixels: at most 20 MiB encoded input, 32 million source pixels, and a
2,048-pixel decoded edge. The message's images divide an eight-million-pixel
budget (32 MiB at four bytes per pixel); temporary decoder/encoded buffers
are additional. Decodes are serialized per platform.

WPF uses a detached, frozen thumbnail; Android samples the native decode and
hands MAUI a thumbnail PNG stream. Navigation cancels queued reads and drops
image references; stale completions cannot update another message. Oversized
or invalid images show localized preview errors without disabling existing
Open/Save/Share actions. Full-size viewing remains an explicit external action.

The WPF presentation test uses generated JPEG/PNG files and checks both themes.
Set `OBK_PREVIEW_CAPTURE_DIR` to an isolated directory to capture that fixture.
For Android, use the isolated Debug verification package described below and
pass `--ez obk_verification_previews true` with `--ez obk_verification true`.
This adds a fictional image message and checks native decode bounds and
corrupt-image rejection; it does not contact a school.

## Documentation screenshots

For focused translation verification without opening a browser or modifying
real accounts, use the same native harness with an isolated output directory:

```powershell
dotnet run --project .\tools\GuideCapture\GuideCapture.csproj -c Release `
  -p:LocalBuild=false -- <output-directory> --translation
```

This captures the actual message action, short/long consent dialogs and Settings
in both themes using fictional data.

`MessageTranslation` is the shared, network-free translation policy. It renders
only the subject/body through the existing inert HTML parser and percent-encodes
the complete plain text. Prefilled Google Translate URLs are limited to 1,900
encoded characters, including query overhead; longer payloads use an empty
translator URL and require explicit clipboard consent, never truncation.
The website query parameters are a convention, not a guaranteed API.
The shared consent workflow copies only a confirmed long request and aborts
before launch if copying fails. No API key, HTTP translation client, browser
automation, translation cache or school-side write is involved.

Windows stores `MessageTranslationEnabled` in the existing appearance JSON;
Android stores `message_translation_enabled` in app-private preferences.
Both default to true when absent. Czech hides the controls without rewriting
the saved preference. Windows uses a `Floater` containing a native button in
the `FlowDocument`; Android uses a centered responsive grid above the label.
Consent is required on every invocation. Android verification launches can add
`--ez obk_verification_translation true` alongside `obk_verification` to include
a fictional long-message fallback fixture; this hook is Debug-only.

The full guide's source baseline and capture methods are recorded in
`docs\user-guide\captures.json`. Reproduce its Windows pairs with the
repository's capture-only harness:

```powershell
dotnet run --project .\tools\GuideCapture\GuideCapture.csproj -c Release `
  -p:LocalBuild=false -- .\docs\user-guide\images
```

This renders the existing WPF controls, prompts and menus using a temporary
DPAPI archive, then deletes that archive. It reuses the gated initial-download
driver and marks fixture. The update-menu fixture performs real checksum
validation over non-executable in-memory bytes and never runs an installer.
It does not modify the user's accounts, appearance file or archive.

For Android, use a dedicated emulator and an isolated Debug package as in
[Android preview](#android-preview), with `ApplicationId=cz.obk.guide.capture`
and `EmbedAssembliesIntoApk=true`. After installation, launch the resolved
activity with:

```powershell
& $adb -s <serial> shell am start -n $activity `
  --ez obk_verification true --ez obk_verification_guide true `
  --ez obk_verification_guide_dark false --ez obk_verification_saved_password true
```

The opt-in guide fixture adds fictional Sent/Excuses examples to the isolated
verification archive and selects the actual Light theme; set
`obk_verification_guide_dark` to `true` for Dark. Navigate the real pages and
menus, wait for them to finish appearing, then capture without PowerShell
binary-redirection ambiguity:

```powershell
& $adb -s <serial> shell screencap -p /sdcard/obk-guide.png
& $adb -s <serial> pull /sdcard/obk-guide.png .\docs\user-guide\images\<capture-id>-light.png
```

For the unlock-page image, also pass `--ez obk_verification_guide_unlock true`.
It opens the real unlock page with a generated fictional code; this
capture-only callback refuses account import. Wait for **Enter words** before
capturing. For download states, instead add
`--ez obk_verification_initial_download true`, enter a fictional password,
and use the existing gated download fixture. For the scanner, explicitly
choose **Scan from PC** and grant camera access on the dedicated emulator.
All guide launch hooks are Debug-only and require `obk_verification`; Release
builds do not contain them.

Keep the inventory, topic galleries and PNG pairs consistent. Run the guide
checker after replacing captures and visually review every pair, including
folder identity, theme, unclipped task controls and absence of private data.
System-owned file/share/permission/installer dialogs are not OBK screen
captures. Stop the dedicated emulator when capture work is finished; do not
replace or uninstall a user's existing reader package.

`docs\images\obk-main.png` is rendered from fictional sample data, without
contacting any school. The Windows and Android light/dark examples in
`docs\images` must also use fictional data and must not reveal school account
details. Regenerate the primary Windows image with a release-style build so
the local development banner is not included:

```powershell
dotnet build .\src\OBK.App\OBK.App.csproj -c Release -p:LocalBuild=false
.\src\OBK.App\bin\Release\net10.0-windows10.0.19041.0\OBK.exe --screenshot "$PWD\docs\images\obk-main.png"
```

The command uses a temporary archive that is deleted afterwards.

Use `--marks-screenshot <path.png>` instead to capture fictional marks in
Subjects, All marks, dark mode and both list densities. The additional
captures use `.recent.png`, `.dark.png`, `.compact.png` and
`.compact-subjects.png` suffixes. All marks arrangement captures use
`.grouped.png` and `.grouped-dark.png`. Chart-state captures additionally use
`.bars.png`, `.history-partial.png`, `.history-unavailable.png`, `.history.png` and
`.history-dark.png`; the fixture includes a numeric-only subject whose weighted
history validates, a modified-grade subject with partial history, and an empty subject.
This also uses a temporary encrypted
archive and never contacts a school.

All marks arrangement uses the shared `MarksArrangement` helper and the same
date buckets as Messages. Child groups are keyed by school/account identity,
not editable names, so equally named children remain separate. Search is
applied before grouping and counts reflect the filtered rows. Windows saves
`MarksSort`/`MarksGrouping` in `appearance.json`; Android uses separate
`marks_sort`/`marks_grouping` preferences. Neither changes Messages preferences.

### Subject history charts

The Windows and Android subject view uses separate Bars and Graph
buttons. Both visualizations start hidden; selecting one hides the other,
and selecting the active button again hides it. Selection is retained across
subjects and children for the reader session, including unavailable subjects.
The existing average gauges
and assessment details remain available.

History reconstructs cumulative weighted averages from current assessments,
grouped by their calendar assessment date (in the timestamp's own offset, not
UTC or edit date), excluding zero-weight assessments. Unknown/unsupported grades
and weights are omitted and their count is labeled; partial histories can differ
from the school average. Complete histories require their final average to
match the school average within half a unit of its displayed precision
(for example, 0.005 for two decimals). Prefix averages retain full decimal
precision; only labels are rounded to two decimals. Same-day contributions
form one point, and dates are spaced proportionally to elapsed days.
Both graph and bar timelines start at the first assessment's calendar month
start, with a vertical guide and no synthetic earlier grades.
The history line uses the theme's continuous mark-color gradient by value:
1.00 green through the intermediate grade colors to 5.00 red. Point markers
use the same interpolation. Colors remain anchored to 1–5 even when the
visible grade axis is narrower; flat segments retain their value's color.
No known weighted grades and a complete-history mismatch have explicit
explanations rather than a guessed graph. When the school provides no 1–5
average, the calculated history is still shown and its explanation says it was
not checked against the school.
The grade axis places 1.00 at the top. Its maximum is the highest reconstructed
average times 1.20, clamped to 2–5 and extended to include the school's numeric
provisional grade when necessary (still capped at 5), then rounded upward to the
next 0.1. When that maximum is at most 3.00, horizontal guides use 0.50 intervals;
otherwise they use whole grades. A dashed horizontal line
marks that provisional grade; missing or unsupported targets are labeled and
not invented. Pale vertical lines mark calendar month starts.
Detailed explanations are available from the information icon in the graph's
top-right corner: hover, keyboard focus or click on Windows; tap for a native
information dialog on Android. Bars and Graph share one fixed tile height, so
switching between them does not move the assessments. The graph has no heading
or partial-history notice; only an unavailable history shows a brief notice in
the tile, and accessible graph summaries retain the full detail.
Edits and late entries affect this
reconstruction; it is not a record of past school-displayed values.
Percentage subjects use `SubjectPercentages` for assessment values and the
same `GradeHistory`/`GradeChart` renderers with `IsPercent` set on history.
Both clients use the same fixed 0–100% layouts. Bars prefer school percentage
labels, falling back to valid earned/max points; status-only assessments stay
unknown and selectable. Ordinary numeric grades mixed into a percentage
subject disable percentage charts, including modified numeric grades.
Percentage history requires valid earned and maximum points for every
assessment, then calculates cumulative earned / cumulative maximum × 100 per
calendar date, without applying grade weights. Missing points and school-average
mismatches have explicit unavailable reasons; validation reuses the grade
history's displayed-precision tolerance. Missing school averages yield unchecked
histories. Percentage text alone is never treated as an equal-weight contribution.
The continuous palette maps 100% to green and 0% to red for bars, lines and
markers; this is colour interpolation only, not conversion to numeric grades.
Percentage histories have no provisional-grade target and stay excluded from
child-wide 1–5 aggregation.
Child-wide charts reuse these exact renderers on each child's overview, with
equal weighting of eligible subject cumulative weighted averages (not pooled
assessment weights). Subjects join on their first eligible assessment date;
same-day points use current-period data only. `ChildGradeCharts` keeps each
account separate and reuses subject-history validation. Points, percentages and
other scales are excluded; complete histories that disagree with the school's
average are excluded too. Subjects without a school average are included and
listed as not checked. Valid partial histories retain the omitted count.
The overview lists included/excluded counts, per-subject reasons, the period and
reconstruction limitations. It does not force the endpoint to the school's
averages or the existing overall summary, or invent an aggregate provisional
target. The existing summary gauges retain their meaning. Bar height remains
assessment weight; original grades, zero-weight bars and unknown hatching are
preserved. Bar IDs combine account identity and the subject/assessment key, so
clicks cannot open another child's assessment with the same server ID.

Windows overview routes and Android's child-summary links open these charts.
Back from Android subject/assessment details returns to the overview when opened
there. The common Bars/Graph/Hidden preference remains session-wide, including
across overview and subject pages. Charts stay outside the subject-list scroll
region; on short screens their header has its own scroll region. Windows
All children shows separately labeled child charts, never a combined-child line.
The Windows fictional `--marks-screenshot` harness also emits
`.overview-bars.png`, `.overview-history.png` and their `-dark.png` variants.

`GradeEstimation` interprets
only minus grades `1-`–`4-` (ASCII hyphen or Unicode minus), using base grade plus
the configured decimal offset. Default enabled, offset 0.50, bounds 0.01–0.99
and step 0.01. `GradeScale` and `GradeHistory` share this conversion; points,
plus grades, other scales and unsupported text stay distinct. Calculated
averages ignore zero-weight assessments, including unsupported text.

`GradeEstimationSettings` holds device-wide shared values, a default-off
per-child mode, and overrides keyed by SHA-256 of length-prefixed school URL
and username. No child/account text is stored in these preferences. Enabling
per-child mode copies shared values for children without overrides; disabling
keeps overrides but resolves all children to shared settings. Renaming a child
does not change its key. `Shared.Enabled` is the master gate, including in
per-child mode: `Resolve` requires both master and child enablement while
retaining the child's saved offset and switch. Both native Settings pages
show the master first, then the mode switch and a compact shared editor or all
child rows. Subordinate controls are disabled while the master is off.
Settings are stored in Windows `appearance.json`
and Android `grade_estimation` preferences JSON, with defaults for older installs
and explicit validation of offsets and saved data. Platform views pass effective
settings into `MarksCatalog`; school text and authoritative averages remain unchanged.
Modified provisional grades use the same configured offset for the history
target line and carry an asterisk in its explanation.
Estimated bars, subject notices, assessment details and history information
distinguish configured numeric estimates from school data.

The saved `RoundSubjectAverages` boolean in Windows `appearance.json` and
Android `round_subject_averages` preference defaults to false. The Semester end
checkbox uses it for `GradeScale.Overall` in Marks and child overviews only. False keeps
the arithmetic mean of eligible subject averages; true maps each average
through the half-down `GradeScale.Band` rule before taking the mean. Both
modes retain equal subject weighting, separate accounts, existing eligibility
and two-decimal result rounding. Percentage results and reconstructed history
do not use this preference. Switching recomputes summaries from loaded data
without a network request. The UI calls true mode Semester-end estimate,
not an official final grade.

`MarksEntry.RoundedValue` uses the same eligible subject average and
`GradeScale.Band` rule for the subject-row estimate. The native row views show
it only with the Semester end checkbox checked, left of the smaller
theme-muted original value. Render-only scaling enlarges the digit while
retaining the current-value font's layout height so toggling does not resize
the rows. Rounded digits reuse the same theme-aware grade palette as chart
bars. Windows has one checkbox in the left Marks pane; its right overview
follows the saved mode without another control.

Only rounded grade 1 uses bold weight; grades 2–5 retain normal weight.
For a single-child Windows overview, `MarksViewModel.OverviewTitle` names the
child even without an explicitly opened child overview. The redundant section
title, reconstructed-average header line and Period dates are omitted.
History coverage reports subjects used out of all subjects, plus assessments
skipped within the used subjects. The school-provided period remains in cached
metadata and detailed history information. Multiple-child overviews keep their
section titles. This changes presentation only, not history or average data.
The source `Value` remains unchanged. Assessment rows and ineligible subjects
never acquire a rounded value; accessible descriptions identify both values.

## School directory maintenance

`data\schools.json.gz` is a gzip-compressed UTF-8 JSON snapshot of the public
[Bakaláři directory](https://sluzby.bakalari.cz/api/v1/municipality). The Windows
application embeds the snapshot and uses it for offline school search in the
sign-in window; choosing a result populates the HTTPS base URL. Search matches
school names, town associations, and school-specific URL text. Results appear
only when fewer than seven schools match, and manual URL entry remains
available. There are no startup downloads or scheduled refreshes.

The decoded format contains `formatVersion` (currently 1), `source`, `fetchedAt`
(UTC), `municipalityCount`, `expectedSchoolCount` (named groups only),
`schoolCount` (unique collected records), `invalidUrlCount`, `complete`,
`excludedMunicipalities`, `diagnostics`, `municipalities`, and `schools`.
Each municipality has its upstream `name` and `schoolCount`, `retrieved`, and
`returnedSchoolCount` (usable records before deduplication). Each school has
`id`, `name`, the exact upstream `schoolUrl`, `urlValid`, and
`municipalityMatches`. Lookups can include neighboring towns: these matches are
query associations, not verified geographic assignments. Schools are deduplicated
by ID. Conflicting duplicates retain the first record in stable municipality
order and produce a diagnostic.

URLs are directory data, not verified API availability. Legacy HTTP URLs and
malformed URL strings are retained verbatim, not repaired or contacted; malformed
values have `urlValid: false`.

The upstream index includes an unnamed municipality whose schools cannot be
retrieved through its lookup API. This agreed exclusion is recorded with its
advertised count and reason in `excludedMunicipalities`, not silently discarded.
Refreshes are best-effort: individual lookup failures and malformed school
records are skipped, with warnings and metadata diagnostics. A second index
check detects changes during collection, but failure of this recheck does not
discard usable records. The unique total is compared with the index's advertised
named-group count; mismatches produce diagnostics, not a failed refresh.
`complete` is false if there are diagnostics, exclusions, or malformed URLs.
This cannot establish that the upstream directory itself lists every school
using Bakaláři.

The initial index must be valid and at least one usable school must be collected;
otherwise the refresh fails and preserves the previous snapshot. A partial
refresh may contain fewer schools than the previous snapshot: inspect coverage
and diagnostics in the update PR before merging. Failed towns are not backfilled
with stale records.

Maintainers can run **📚 School directory refresh** from GitHub Actions using
**Run workflow**. It refreshes from `main`, commits only changed compressed data
to a new maintenance branch, and opens a pull request; it never commits directly
to `main`. Review or close a pending directory-update PR before running again.
Enable **Allow GitHub Actions to create and approve pull requests** in the
repository's **Settings > Actions > General > Workflow permissions**. No school
credentials or additional secret are needed.

PRs created with `GITHUB_TOKEN` do not automatically trigger other workflows.
Run **🧪 Validation** manually on the maintenance branch and review its result
before merging. A failed publication step reports an error; inspect any pushed
maintenance branch before retrying.

Local maintenance needs Python 3.10 or later, with no third-party dependencies
(Python remains development tooling, not an application runtime):

```powershell
python -m unittest discover -s .\tools -p "test_school_directory.py"
python .\tools\refresh_school_directory.py
```

The tool uses four concurrent requests with 30-second timeouts, performs no
school-login requests, and writes the compressed file atomically after collection.
An unchanged directory and diagnostics preserve the previous retrieval timestamp
and bytes, so merely running a refresh does not produce an update PR.

To inspect the snapshot locally without saving a plaintext duplicate:

```powershell
python -c "import gzip,json; d=json.load(gzip.open(r'data\schools.json.gz','rt',encoding='utf-8')); print(d['fetchedAt'], d['schoolCount'], d['municipalityCount']); print(d['excludedMunicipalities'])"
```

Gzip hides school names from basic plaintext crawling, but it is **not encryption
or access control**. Anyone with the file can decompress it. Do not publish a
plaintext duplicate alongside it; compression does not hide names in upstream
public sources or elsewhere on a website.

## Automatic updates

On Windows, OBK checks the latest stable [GitHub release](https://github.com/iricigor/OBK/releases)
one minute after an account is opened, then every five minutes. The status bar shows
the installed version when current. A newer installer is downloaded in the
background and verified against the release's `SHA256SUMS.txt`; a failed
check or download shows a message and is retried at the next interval. Once ready,
**Update and restart** installs it silently and reopens OBK. Its dropdown offers
**Ignore during this session** and **Install when I exit**. Clicking **You're on the
latest version** (or a check error), or **Settings > About > Check now**, checks again
immediately. There is no setting to
disable checks yet; only HTTPS assets from this repository's releases are used.

## Application icon

The **Layered bookmark** icon represents saved school information and offline
reading: a blue rear page, off-white front page and a left-offset teal bookmark.
It follows the approved mockup variant 1 in #102, with no enclosing Windows tile or glow.
The front page has a thin gray-blue outline for separation from light backgrounds;
the same outlined artwork is used in both themes and by the Windows shell.
`tools\make_app_icon.py` generates both `src\OBK.App\Assets\OBK.ico` for the Windows
executable, windows, and installer, and
`src\OBK.Android\Resources\AppIcon\obk.png` for the Android launcher and splash.
Both platforms use the same authored geometry and blue/teal palette.
Windows includes 16, 20, 24, 32, 40, 48, 64, 128, and 256 px frames; frames up to
32 px use pixel-aligned pages, solid colors and a visible bookmark notch for
title-bar and taskbar clarity. Larger frames use gently slanted pages and
restrained shading. The 512 px Android image centers 288 px artwork so it fits
the central 72 dp circular mask of Android's 108 dp adaptive foreground.
MAUI supplies an opaque navy (`#163A5F`) launcher background; the Windows
background remains transparent. The Pillow generator is the editable source;
the generated concept sheet is not used as a raster source.

Regenerate and check both assets with Pillow installed:

```powershell
python .\tools\make_app_icon.py
python -m unittest discover -s .\tools -p "test_make_app_icon.py"
```

## Main-window frame

The main window retains its custom WPF title bar. On Windows 11 (build 22000
or later), it requests `DWMWCP_ROUND` through `DWMWA_WINDOW_CORNER_PREFERENCE`
once its native handle exists. A one-DIP `WindowChrome.GlassFrameThickness`
keeps WPF from installing a window region, which would block native rounding.
The existing opaque content stays in place; no per-pixel transparency or
manual window-region clipping is used.

Windows controls the final appearance: restored windows can be rounded,
while maximized/snapped windows and some virtualized or remote environments
remain square. Native API failures are reported in the status bar after
initialization, without preventing offline use. Windows 10 retains the
existing frame, and login/prompt dialogs are unchanged.

## Message-reader surfaces

The Windows reader uses the blue-shades treatment tracked in #60: a
slate-blue subject/sender header, a lighter blue band for possibly related
messages, and the existing neutral body surface. The related band is hidden
when there are no matches. Both themes use dedicated dynamic brush resources
so theme switching preserves readable metadata and navigation links.
Message discovery, navigation, attachments, and reading-size behavior remain
unchanged. Attachments stay below related messages and above the body, on
their own neutral-shaded surface. This band is hidden when there are no files;
file cards and attachment actions are unchanged.

## Automatic refresh intervals

Both platforms offer Off, 15 minutes, 30 minutes, 1 hour, 4 hours, and 24 hours.
The shared `RefreshIntervals` helper validates the preset values and supplies
localized labels.

Windows saves `RefreshIntervalMinutes` in `appearance.json`; older files
default to Off. A window-owned dispatcher timer follows the saved interval and
is stopped on close, including window replacement during language changes.
Changing the interval restarts the timer without restarting the app. Checks run
only while OBK is open, including minimized, and use the selected child scope
and **Always refresh all children** setting. Automatic and manual refresh share
a guard acquired before the first asynchronous store read; automatic checks
skip busy operations and report missing passwords without opening sign-in.
Manual refresh retains its sign-in prompts. Off stops future timer ticks;
an already running refresh may finish.

Android persists `refresh_interval_minutes` separately from its existing
`scheduled_checks` enable preference. Enabled older installations retain the
1-hour interval and disabled installations stay Off. Android's approximate
background scheduling and notification behavior are described below.

## Initial sign-in downloads

Windows and Android show an inline **Login successful** confirmation immediately
after receiving a valid access token, separately from message progress. All
message folders remain foreground on the sign-in screen and are saved before
attachments begin. Only then, while an attachment download is active, does
**Download attachments in background** offer entry to the reader. The original
task, client and synchronization guard remain alive until files finish or fail;
there is no second message download or unobserved fire-and-forget task.

After entering the reader, **Add child** remains available. The shared
`InitialDownloadQueue` reserves each submission's position before authenticating
it, validates credentials immediately, then runs message/attachment transfers
consecutively in submission order. A failed authentication releases only that
submission, not the predecessor's place in the chain. Duplicate school/username
submissions are rejected while pending. Authentication tokens remain in memory
and are released at completion; passwords follow the existing remember choice.
Queued additions update account history without changing the last/current
account. Their sign-in closes after authentication; later completion never
closes a newer sign-in or activates a different child.

Windows retains its refresh guard for the entire batch. Android transfers retain
the foreground and process-wide sync gates, including waiting for a running
scheduled check. Other account changes and manual refresh remain unavailable
during the batch. The queue retains named failures while allowing subsequent
children to download; the reader reloads completed children's archives without
changing the selected child scope.

The reader shows a compact bottom strip with successfully cached/total unique
attachments for the active download, the active and next child's names, a
keep-open reminder, a reduced-motion-aware activity indication, and details. Android
also shows it while an individual message is open. Cache hits count as complete,
but an in-progress or failed file does not count until its encrypted transaction
commits. Open/share/save actions become available as individual files commit,
without changing the selected message or its opened state.

Authentication failure has no success confirmation. Message failure retains the
previous archive; attachment failure retains the newly saved messages and any
complete files, with distinct errors and retry guidance. Retry sign-in or
**Refresh** reuses cached files. Refresh keeps its existing account-selection and
all-or-nothing message-archive behavior.

“Background” is in-app reading only. Closing OBK or Android suspending it can
interrupt downloads; this flow does not schedule an OS background job. Progress
remains readable with system animations disabled.

## Interface text and localization

App-owned interface text lives in `.resx` resource sets. English is the neutral
language; Czech, Ukrainian, and German are also supported.

The Windows language button combines a fixed globe icon with the current
EN/CS/UK/DE code and cycles English → Czech → Ukrainian → German → English beside
the theme button, including sign-in. Android places EN/CS/UK/DE in the reader's
status footer and in the native
toolbar on settings, sign-in, and message pages. Language changes retain the
saved System/Light/Dark appearance choice and the open navigation stack.
The tooltip/accessibility
description names the next language. An explicit choice is stored in
`language.json` beside the Windows database or in Android's app-private data
directory. No account data or credentials are stored in this file.

Without a saved choice, the Windows display language or Android locale selects
English, Czech, Ukrainian, or German; any other language selects Czech. Missing
settings use OS detection; unreadable or invalid settings report an error rather
than silently ignoring corruption. A failed save reports an error and keeps the
current language so the selection can be retried.

Switching rebuilds the Windows window or Android navigation stack immediately,
without restarting or downloading school data. The account, folder, selected
message, search, and existing sort/group state are preserved, as are sign-in
form fields. Windows retains its update controller and appearance settings.
Rebuilt Windows windows stay DWM-cloaked until their first frame renders, and
the previous window closes only then, so switching does not flash a blank white
window.
Switching is unavailable during synchronization, archive loading, or attachment
operations. Display dates use shared translatable layouts; month group names
and numbers use the selected culture. API/storage formats and school content
remain unchanged. Resource lookup and formatting use the selected culture
explicitly, including asynchronous work started before a switch.
Date searches include all supported languages' layouts so switching does not
invalidate a query containing a month name or abbreviation from another
supported language.

| Resource set | Used by | Generated class |
| --- | --- | --- |
| `src\OBK.Core\Localization\SharedStrings.resx` | Errors, folder names, date groups, and other text shared by both apps | `OBK.Core.Localization.SharedStrings` |
| `src\OBK.App\Localization\AppStrings.resx` | Windows app only | `OBK.App.Localization.AppStrings` |
| `src\OBK.Android\Localization\AppStrings.resx` | Android app only | `OBK.AndroidApp.Localization.AppStrings` |

`src\Localization.targets` generates a public class with one property per key
before compilation, so a misspelled key fails the build. WPF uses
`{x:Static loc:AppStrings.Key}` with
`xmlns:loc="clr-namespace:OBK.App.Localization"`; C# uses the class directly.

Conventions:

- Keys are PascalCase and prefixed by area (`Login…`, `Settings…`, `Error…`).
- Text with inserted values uses composite placeholders (`{0}`, `{1:N0}`) and
  `Localized.Format(...)`, never concatenated fragments, because word order
  differs between languages. Each placeholder is described in a `<comment>`.
- Persisted or compared values (theme, sort and grouping options) remain
  invariant identifiers; only their display text is localized.
- School-provided content (messages, names, attachments), technical
  identifiers, and `--smoke-test` diagnostics are not localized.
- API requests and stored data stay culture-independent.

To add a language, add `<Name>.<culture>.resx` (for example
`AppStrings.uk.resx`) next to each neutral file, translating every key. Runtime
falls back to English for missing keys, so completeness is enforced by a
separate check instead. The **Localization resource completeness** job in
**🧪 Validation** requires Czech, Ukrainian, and German, discovers any
additional languages and resource sets, and fails on invalid XML, a language
missing from any resource set, missing or extra keys, duplicate keys, empty
values, or placeholders that differ from English. This required list also
catches removing every resource file for one supported language. Run it locally
with:

```powershell
python -m unittest discover -s .\tools -p "test_check_localization.py"
python .\tools\check_localization.py
```

## Purpose and scope

OBK is a read-only Bakaláři Komens client that downloads messages for offline
reading. Sending messages is out of scope.

The Windows client uses C#/.NET 10 LTS with WPF and SQLite storage, published
self-contained. Users need neither Python/Tkinter nor a separately installed
.NET runtime. WPF is Windows-only; planned macOS, Linux, Android, and iOS
releases will need a separate presentation implementation.

### Absence data

The shared account refresh reads `GET /api/3/absence/student` alongside Marks
and Messages for initial, manual, and already-enabled automatic refreshes.
Marks and Absences share the `/api/3/user` capability response. An explicitly
absent `Absence` module skips the endpoint; unknown capability does not. Empty
subject results are reported as empty only with a verified
`ShowAbsencePercentage` right. A missing subject result does not hide daily
records. Absence endpoint failures are shown in the Absences destination
without suppressing successful message downloads or Android message alerts.

The `absences` SQLite table is keyed by normalized school URL and username.
Its snapshot (including the last successful timestamp) and latest refresh
outcome are separately protected with the existing Windows DPAPI or Android
Keystore-backed provider. A failed refresh updates only the outcome; opening
Absences reads the local store. Forgetting the password keeps the offline
archive. Dates preserve the school's calendar day. Month groups and the
all-subjects footer add each reported counter independently; month groups
carry their day rows and start collapsed. A subject's total absences is the
sum of `Base`, `Late`, `Soon`, `School` and `DistanceTeaching`, and its rate
is that total divided by `LessonsCount` (unavailable when lessons are zero).
Rates strictly above 12.5 % are flagged as warning and above 25 % as danger.
The [Bakaláři help](https://napoveda.bakalari.cz/wa_absence_zames.htm)
describes configurable inclusion of some absence types that the mobile API
does not expose, so the info text notes the school may calculate its rate
differently. Zero counters are rendered as a muted en dash and zero rates as
a muted 0.0 %. `AbsenceTable.Sorted` performs a stable sort on columns with
at least one non-total value above zero, keeps total rows last and sorts day
rows inside each month; the sort cycles descending, ascending and off, and is
kept per table instance, so it resets when the tables are rebuilt. Test fixtures
contain fictional data only.

### Event data

The shared account refresh reads `GET /api/3/events/my` and `GET /api/3/events`
after Absences, reusing the same `/api/3/user` response. Only an explicitly
absent `Events` module skips both requests; unknown capability does not.
Without a `from` date, both return the current school year. A live aggregate-only
check of three parent accounts at three schools (see
[#197](https://github.com/iricigor/OBK/pull/197)) found `/events` equal to the
union of `/events/my` and `/events/public`, with identical payloads for shared
IDs. `/my` held the events for the child's class or listing the child; other
classes' events and events without classes appeared only in the full list.
The community-documented `/events/public` is therefore not requested.

Each event is stored once per ID and flagged when `/my` returned it. That flag
drives the default view; **Show all school events** adds the rest. Titles,
plain-text descriptions (line breaks kept, no HTML interpretation), dates, the
all-day flag, type, classes, teachers, rooms, note and change time are kept.
Class, teacher and room sets are included when they carry a name. Placeholder
references without letters or digits (for example ` ()`) are dropped. Student
lists are neither shown nor stored, because they can name other pupils. The
undocumented `IntervalDate`, `IntervalStartTime` and `IntervalEndTime` fields
duplicated the start and end values in every observed event and are ignored.
Dates keep the school's clock time from the response offset. An unexpected
structure in the documented fields marks the refresh invalid rather than
storing a partial list.

The `events` SQLite table has the same shape and protection as `absences`: the
last successful snapshot with its download time and the latest outcome, keyed
by normalized school URL and username. A successful refresh replaces the
snapshot, so cancelled events disappear and, once the school stops returning
the previous school year in summer, so do its events. Missing, denied, invalid
and failed refreshes keep the previous snapshot and are reported per child.
The rollover behavior comes from community documentation and has not been
verified.

`EventAgenda.Build` is shared by Windows and Android. It merges the scope's
children by school URL and event ID, so an event listed for siblings at one school
appears once. The newest snapshot's version is shown, with a chip per child:
filled when the event concerns that child and outlined when that child's school
only lists it. Each date of a multi-date event is its own row. Upcoming dates (ending
today or later) come first in date order, then undated events, then past dates
newest first under "Past ·" month groups. Search uses the message search folding
across the event's text fields, child names and date formats. Empty agendas distinguish
missing accounts, no matches, no published events, no events concerning the
child and no upcoming events. Test fixtures contain fictional data only.

### Android implementation milestone

The Android reader is tracked in [#25](https://github.com/iricigor/OBK/issues/25).
The agreed target is Android 10 (API 29) or newer, using an Android-only .NET
MAUI application with shared C# core logic. Core portability and Android
Keystore-backed storage come first, followed by school sign-in, multiple
accounts, manual refresh, offline message folders/search, and downloaded
attachment viewing/export in the same milestone. Windows keeps its existing
DPAPI protection and behavior.

The first distribution target is an APK from GitHub Releases. Localization,
Play Store publishing, background sync, notifications, and Windows archive
import are excluded from this milestone. The implementation remains read-only
toward school servers and requires device verification before merge.

### Android preview

Android presentation changes use the Windows reader's hierarchy as a reference:
message content comes first, metadata and account management are secondary,
and colors have semantic light/dark roles. Keep Android-native navigation,
48-dp touch targets, and system text scaling rather than copying the desktop's
three-column layout. UI refinement does not imply adding missing desktop
features or implementing the separately tracked language controls.

The reader uses an integrated search bar above the list: the hamburger opens
a 280-dp navigation drawer headed **OBK / Offline Bakalari Komens** with three
compact sections. **Children** lists **All children** (first when more than one
account exists), each child and **Add child**; **School** lists **Noticeboard**,
**Inbox**, **Sent**, **Excuses**, **Marks**, **Absences** and **Events**; **Application** lists
**Manage accounts** and **Settings**. Each section has its own blue-gray tint and
a 6-dp left rail in the same hue (light and dark variants), with uppercase
headings announced as headings. Tint and rail separate the groups, so there are
no dividers and only a 4-dp gap between sections. Every row keeps a 48-dp touch target, and
destination icons line up with the child avatars. Child and folder rows show
blue new-message counts. The active child, folder, Marks, Absences or Events row uses a
drawer selection fill that stays distinct from the section tints, with bold
blue text; the active folder is announced in the drawer.
Selecting a folder or child closes it. Account rows show a 40-dp avatar, name, school
where available, and active status. The 56-dp header avatar overlaps the left end
of the 48-dp search surface by 4 dp above and below; in the all-children scope it
shows up to three overlapping child avatars. The refresh icon follows the selected
child scope, unless **Always refresh all children** is enabled in Settings.
The avatar opens a normal chooser page with **All children** and each account's
identity row (avatar, name, school, username and active status), without management actions.

**All children** is the default scope and is remembered. It merges every account's
cached folder, shows each row's 40-dp child avatar and `Child · Sender`, and opens
messages and attachments with the owning account. Selecting a child filters to that
account. Message rows use 8-dp horizontal padding.

Search is an `Entry` with OBK's own icons, so the native SearchView magnifier is
gone. Focusing it hides the menu, avatar, and refresh, giving the field the whole
header; the back arrow or system Back clears and closes search. The keyboard action
is **Done** because results update 200 ms after typing stops, using the shared
Windows accent-insensitive matching on rendered message text, sender/recipient,
and localized dates. The sliders button shows the Group (None, Date, Child, Sender,
Subject) and Sort (Date, Sender, Subject) chips; ordering and date-group labels come
from the shared `MessageInsights.Arrange`. **Child** is Android-only and appears in
the all-children scope. Android defaults to Date grouping; both choices are saved.
Tapping a group header collapses or expands that group; the header shows a
chevron and the group's message count, and TalkBack reads the title, count and
state. Groups expand again when the folder, child scope, grouping, sort or
search changes, or the reader is recreated (restart or language switch);
**Refresh** and background reloads keep collapsed groups.

Messages in Inbox and Noticeboard not yet opened on this device show a bold subject,
blue date, and dot. Opening one records its ID in the encrypted `opened_messages`
table, per account; nothing is sent to the school. The first time an account with
a cached archive loads, all its existing messages are recorded as opened, so
upgrades and newly added accounts start with no new messages; only messages
arriving in later refreshes or scheduled checks are new. Sent and Excuses never show as new.
Tapping a row selects that account and returns to the reader; language switching
also rebuilds the chooser. Sync status stays below the list. Refresh summaries
expire after one minute using monotonic elapsed time; a new operation or leaving
the reader cancels the pending reset so it cannot overwrite newer state.
**Settings** groups one-tap segmented controls into **Appearance** (**System**,
**Light**, **Dark**), **Reading** (**Small / Medium / Large** reading sizes and
**Compact / Relaxed** list density), **Refresh** (**Always refresh all children**,
off by default and remembered across restarts), **Scheduled checks** (see
[Android scheduled checks and notifications](#android-scheduled-checks-and-notifications)),
**App updates**, and **About** (GitHub repository link). The list uses two lines: a
single-line, ellipsized subject and right-aligned short date, then an ellipsized
sender. Rows of messages with attachments show a paperclip on the sender line,
before the new-message dot, and TalkBack adds "Has attachments". Older years
remain visible in dates; full timestamps stay in the reader.
Both densities are tighter than the previous three-line layout; rows retain a
48-dp minimum touch height and grow with system font scaling. Reading sizes use
the desktop's 0.9 / 1.0 / 1.15 scale factors on Android's existing type sizes.
The single-line footer abbreviates the last sync to Today / Yesterday / 2-9
days ago plus the local time. Older syncs use a short date (including a year only
for previous years) plus time. The language control remains in the right-hand
auto-sized column; long status text truncates instead of pushing it off-screen.
Font and spacing resources update live and persist independently across restarts
and language changes. Medium / Relaxed are the defaults. List density also sets
the message header: **Relaxed** stacks subject, sender and date; **Compact** uses
two rows (subject; sender with the date and time on the right) and less padding.
Appearance applies immediately and persists in app-private preferences; this
non-sensitive UI preference is separate from encrypted school/account settings.
The child avatar reuses the desktop's six contrast-paired light/dark colors.
FNV-1a hashes the school URL plus username, so account ordering, renaming and
language changes do not change the assignment (color collisions are possible).
A one-word child name uses a 24-sp initial instead of 16 sp only when every
explicit child name is one word; school/account fallback labels are excluded
from that check and retain their normal size.
Message rows alternate between the surface and a pale theme-specific stripe on
both platforms. Stripes follow the current filtered/sorted message order,
continuing across Windows group boundaries. Selection and
hover take precedence over stripes on Windows. No other lists are striped.
On sign-in, school search is primary; **Enter school
address manually** reveals the editable HTTPS address (already visible for
an existing account). Message links and attachment actions stay explicit taps,
with privacy notices beneath the content. Appearance follows Android by default.
Opened messages reuse desktop's light/dark shaded header with contrasting
secondary text, plus a separate attachment band when files are present. The
message body remains on the normal reader surface. Below the header, the same
light-blue **Possibly related** band as on Windows lists likely previous and next
messages, found by the shared heuristic within the owning child's archive and
labelled with relative days (see [Windows desktop client](#windows-desktop-client)).
Each link is a single 48-dp row showing the direction, relative day and sender;
a second line shows the subject only when it differs from the open message's
subject, ignoring case, diacritics and reply or forward prefixes. TalkBack also
reads the exact date and the subject. The info button
explains that matches are heuristic. Tapping a link opens that message on top
with its owning account and marks it opened; Back returns. The band is hidden
when there are no matches and for Noticeboard messages.

The launcher icon uses `Resources\AppIcon\obk.png` declared as a `MauiIcon`.
The Android application manifest must reference MAUI's generated `@mipmap/obk`
and `@mipmap/obk_round` resources for normal and round launcher icons.
`src\OBK.Android\OBK.Android.csproj` targets `net10.0-android` with minimum API
29. `OBK.Core` also targets portable `net10.0`, and `LocalStore` accepts an
`ILocalDataProtection` implementation and an explicit database path. Its
Windows defaults and static DPAPI helpers remain compatible with existing
archives. Non-Windows callers cannot use the Windows defaults.

Android stores the database in the app-private data directory. An AES-256 key
is generated in Android Keystore; each encrypted value uses AES-GCM with a
fresh 12-byte nonce, an authentication tag, a version byte, and a fixed OBK
context authenticated as associated data. Settings, message payloads, attachment
metadata, and attachment chunks use this protection. Account identifiers and
archive index fields retain the shared database's existing layout; the whole
SQLite file is not encrypted. Hardware-backed key storage depends on the device.
Missing keys and failed authentication are explicit errors, never a reason to
create a replacement key for an existing database or store plaintext.

Device backup is disabled. Uninstalling deletes app data and its key.
Passwords are retained only with **Remember credentials**; use **Menu >
Manage accounts > Forget this account's saved password** to remove a saved password
without deleting the offline archive. API tokens stay in memory.
**Manage accounts** is a dedicated page, not an action sheet tied to the active
child. It lists all known accounts, marks the active account, shows school,
username and saved-password status, and exposes per-account sign-in and password
forgetting. Forgetting requires confirmation; no account or archive deletion is
offered. **Add child** stays fixed beneath the scrollable list. Avatar colors
and initials match the reader. Returning from sign-in reloads the account list;
language switching rebuilds this page while retaining the navigation stack.

Message HTML is parsed into native text rather than loaded into a browser.
Links open only on an explicit tap. Attachment opening/sharing creates a
decrypted file in the app-private `attachment-view` cache; these copies are
deleted on the next app start. **Open** sends Android an `ACTION_VIEW` intent
for that single file through OBK's dedicated attachment `FileProvider`, with a
temporary read grant; if no installed app handles it, OBK shows a localized
error. **Share** uses the system share sheet with the same MIME type. The
MIME type comes from the filename extension when it is on OBK's openable list
(which also controls whether **Open** is shown); otherwise OBK uses the
server's normalized type (parameters such as `charset` removed). It falls back
to `application/octet-stream` when that type is missing, invalid, generic, or
risky (HTML, SVG/XML, scripts, APK, executables). Recipient apps and
deliberately saved/shared copies are outside OBK's control. No Windows
`Zone.Identifier` stream is created on Android; Windows exports retain that
protection.

Install the .NET 10 SDK, then the Android workload and its dependencies:

```powershell
dotnet workload install maui-android
$env:ANDROID_HOME = "$env:LOCALAPPDATA\Android\Sdk"
$env:JAVA_HOME = "$env:LOCALAPPDATA\Microsoft\jdk-21"
dotnet build .\src\OBK.Android\OBK.Android.csproj -t:InstallAndroidDependencies `
  "-p:AndroidSdkDirectory=$env:ANDROID_HOME" "-p:JavaSdkDirectory=$env:JAVA_HOME" `
  -p:AcceptAndroidSdkLicenses=True
.\packaging\build_android_preview.ps1
```

The installer target accepts Android SDK licenses; review them before running.
The build script produces `dist\OBK-android-preview.apk` and
`dist\ANDROID-SHA256SUMS.txt`. Assemblies are embedded in the APK, so it can be
installed without .NET fast-deployment tooling. Trimming is disabled to preserve
the shared core's reflection-based JSON contracts in this initial reader.
Release AOT compilation is also disabled because the Android SDK requires
trimming for AOT; this keeps the same untrimmed core contracts in release APKs.

For a connected device, select its serial explicitly:

```powershell
& "$env:ANDROID_HOME\platform-tools\adb.exe" devices -l
& "$env:ANDROID_HOME\platform-tools\adb.exe" -s <serial> install -r .\dist\OBK-android-preview.apk
```

Verify school search/sign-in, multiple children, refresh, process restart and
offline reading, folders/search, attachment opening/sharing (a PDF opens in a
PDF-capable app, and an unsupported type shows an error without crashing),
missing-password
and network errors, system Back, dark theme, and enlarged system text.
Enter real credentials only on the device, never in issue comments or chat.

For developer-only visual verification, the Debug APK accepts the
`obk_verification` Boolean launch extra. It uses a separate
`verification.sqlite3` database with fictional accounts/messages/marks, runs actual
Keystore nonce/tamper and archive/attachment checks, and blocks school access.
Resolve the activity and launch it explicitly:

```powershell
$adb = "$env:ANDROID_HOME\platform-tools\adb.exe"
$activity = (& $adb -s <serial> shell cmd package resolve-activity --brief online.igor.iric.obk | Select-Object -Last 1).Trim()
& $adb -s <serial> shell am force-stop online.igor.iric.obk
& $adb -s <serial> shell am start -n $activity --ez obk_verification true
& $adb -s <serial> logcat -d -s OBK.Verify
```

The verification fixture and launch handling are excluded from Release builds.
Add `--ez obk_verification_absences true` for fictional daily/monthly records,
two subjects with absences and one with none. Use this isolated archive to check
the Marks/Absences drawer buttons, Absences child/search/refresh header and
sync/language/help footer, date and subject search, zero-subject filtering,
and inline counter toggles in both themes. Overall subject totals stay unchanged
when filtering; searching within a month recalculates that month's visible counters.
The marks fixture includes a weighted subject, points-based assessment and empty
subject. Explicit assessment acknowledgement survives repeated verification
launches. Marks refresh is blocked in this mode and must leave the snapshot
intact.
Add `--ez obk_verification_events true` (optionally with
`obk_verification_absences`) for fictional events around the device's current
date: Anna's class trip and past assembly, plus a school open day and another
class's two-date workshop. Tomas's school lists the same events without any
concerning him, so **All children** shows filled and outlined child chips. Use it
to check the Events drawer button, the default child scope, **Show all school
events**, **Show past events**, search, the detail page and language switching
in both themes. Without `obk_verification_absences`, this launch marks the
fixture's absences as unavailable.

Add `--ez obk_verification_calculated_average true` to include a fictional
subject without a school-provided average, for checking calculated-value
asterisks and their visible legend. Existing empty and school-average samples
remain available.

On a shared emulator, build an isolated Debug package rather than replacing
an existing reader installation:

```powershell
dotnet build .\src\OBK.Android\OBK.Android.csproj `
  "-p:AndroidSdkDirectory=$env:ANDROID_HOME" "-p:JavaSdkDirectory=$env:JAVA_HOME" `
  -p:ApplicationId=cz.obk.marks.preview
& $adb -s <serial> install --no-incremental -r `
  .\src\OBK.Android\bin\Debug\net10.0-android\cz.obk.marks.preview-Signed.apk
$activity = (& $adb -s <serial> shell cmd package resolve-activity --brief cz.obk.marks.preview | Select-Object -Last 1).Trim()
& $adb -s <serial> shell am start -n $activity --ez obk_verification true
```

Attachment and update provider authorities follow `${applicationId}`, matching
the runtime package name so preview and release packages can coexist. Do not
uninstall the user's existing reader or capture private-school data for visual
verification.

To verify the initial download flow without school traffic, also pass
`--ez obk_verification_initial_download true`. This resets only the dedicated
fictional `verification-login.sqlite3` database and opens a prefilled example
sign-in page; enter any fictional password. The fixture pauses after
authentication (10 s), at 1/17 attachments (until the background button is
chosen, at most 60 s), and at 3/17 (60 s). To check the dark theme, switch the
device theme, for example with `adb shell cmd uimode night yes`.
While reading, add another child using the same fictional school address, a
different fictional username/name, and any fictional password. This uses a
separate in-memory download fixture per child and never contacts a school.
Confirm the named next-download status, then allow the first fixture's pause
to expire and confirm the next child starts without changing the reader scope.

To exercise saved-password status and forgetting in the dedicated accounts page,
add `--ez obk_verification_saved_password true` to the verification launch once.
This seeds a fictional password for Anna only in the isolated verification
database. Omit that extra on subsequent launches to verify that forgetting
persists; verification mode never contacts a school.
To exercise new-message markers, launch once with `--ez obk_verification true`
to create the opened-state baseline, then add `--ez obk_verification_new_message true`
on a later launch. That adds one fictional message for Tomas dated now; opening it
clears its marker, and the opened state persists across restarts.
Restart without the launch extra for real sign-in. Fictional data does not prove
compatibility with a real school's deployment.

The preview is development-signed and does not use the Windows update service.
Previews signed on different machines are not interchangeable; uninstalling
to switch keys loses local data. Production release signing is separate from
preview signing. No signing key or password belongs in Git.

### Android scheduled checks and notifications

**Settings > Scheduled checks** offers an **Automatic refresh interval** picker:
Off, 15 minutes, 30 minutes, 1 hour, 4 hours, or 24 hours. It replaces the
check-enable switch and retains its saved enabled/disabled state; existing enabled
checks default to 1 hour. **New-message notifications** needs scheduled checks;
**Also notify when nothing is new** needs notifications. Off disables and saves
both notification options as off. They remain off when checks are enabled again.
Turning notifications off also disables empty-check notifications. Disabled
options are greyed out until their parent is on again.

Checks use WorkManager unique periodic work (`obk_scheduled_check`) with the
saved interval, requiring any network connection. `ExistingPeriodicWorkPolicy.Update`
applies interval changes without duplicating jobs, interrupting running work, or
resetting its enqueue time. App start re-ensures the schedule; Off cancels it.
An in-flight download may finish, but no subsequent child is started once checks
are disabled. Android may postpone runs, for example in Doze or battery saver,
and may stop a run after about ten minutes, so timing is best-effort. The worker
(`online.igor.iric.obk.ScheduledCheckWorker`) opens the same encrypted database as the
app (never the verification database) and does nothing when it is missing. For
every child with a saved password, it downloads messages and attachments
exactly like **Refresh**, through the same endpoints; children without a saved
password are not checked. One process-wide lock keeps checks and foreground
downloads apart: a check skips its run while a download is in progress, and
**Refresh** or sign-in waits for a running check. A check reads each child's
saved password under that lock, just before downloading, and never changes saved
logins or the last used child, so a password forgotten during a check is neither
used nor saved again.

Arrivals are Inbox and Noticeboard messages that a check downloaded and that
are not opened in the reader. The opened-message baseline is recorded before
each download, so arrivals also stay new in the reader. After a school-year
change, the first check counts every unopened message of the new year; an
account's very first download is recorded as opened, like the reader's first
load, and announces nothing. A running app reloads its archives from the device
after a check that changed them.

With notifications on, a check with arrivals posts one summary for all children
on the **New messages** channel. A single arrival is titled with its sender
(the localized message count when no sender is supplied) with its subject as text.
Several arrivals have a plural-aware title and up to five `Sender: Subject` lines
(`Subject` without a sender) when all arrivals belong to one account; mixed-account
summaries retain `Child · Sender: Subject` (`Child · Subject` without a sender).
Account identity, not the display name, determines whether child labels are needed.
Lines are newest first; when more arrived, the last
line reads `+N more`. Children that could not be checked follow (sign-in needed
or check failed). The notification time is the newest arrival's sent time. Each
summary has its own ID, so earlier ones remain. With **Also notify
when nothing is new**, a check without arrivals instead posts a status on the
low-importance **Check status** channel, replacing the previous status. Texts use
the saved interface language. Titles and lines contain child names, senders, and
subjects; lock screens set to hide sensitive content show only the plural-aware
count title, without an avatar.

The monochrome OBK small/status-bar icon adapts the app's layered pages and
bookmark using transparent cutouts so Android can tint it. Arrival notifications
also show a large icon rendered from the reader's existing initials, account
palette, and overlapping-avatar layout: the child's avatar for one child with
arrivals, or the all-children identity for multiple children with arrivals.
Children whose check failed do not affect that choice. Colors follow Android's
notification light/dark mode; status-only notifications keep the neutral icon.

Tapping an arrival notification opens only its affected accounts, in Inbox if
any arrival was in Inbox, otherwise Noticeboard. This includes arrivals omitted
from the five-line summary. A temporary reader scope supports a subset of several
children, with their names in the summary and their avatars in the child selector.
Explicitly choosing a child or **All children** leaves that temporary scope;
notification navigation does not overwrite the saved child preference. Status
notifications, and older notifications without a destination, open all-children
Inbox. Navigation reloads the device's offline archives without network access.

Each notification has its own immutable pending intent, keyed by notification
ID, so a newer check cannot replace an older card's destination. Its payload
contains the folder and SHA-256 account identities derived from school URL and
username, never passwords or child names; renaming children or duplicate names
cannot redirect a tap. Accounts since removed are excluded rather than widening
an arrival notification to unrelated children. Cold starts and taps while OBK
is running use the same destination; opening Recents does not replay a tap.
Notifications are local; OBK has no push service.

For manual verification, enable scheduled checks and notifications, then check
one child's Inbox arrivals, Noticeboard-only arrivals, and arrivals for two of
three saved children. Expect one card per run with the matching single/group
avatar, no child labels in single-account arrival text, and child labels on
mixed-account arrival lines. A tap opens exactly the affected scope in the first arrival folder.
Post a later card and tap the older one to verify its destination is unchanged.
Repeat with OBK backgrounded and after stopping its process, with duplicate or
renamed child labels, in Android light/dark mode, and with lock-screen sensitive
content hidden. Check that status-only cards remain neutral and open all-children
Inbox, and that explicit child selection exits the temporary scope.

Android 13 and later require the `POST_NOTIFICATIONS` permission, which OBK
requests only when the user turns on **New-message notifications**. If it is
denied, or notifications are later blocked, the switch shows off with guidance
and an **Open Android settings** button for OBK's notification settings;
returning to Settings rechecks the state. WorkManager merges the network-state,
wake-lock, boot-completed and foreground-service permissions it needs into the
manifest.

### Google Play internal release automation

After GitHub publication, the Release workflow downloads that version's
`OBK-<version>-android.aab` and `ANDROID-AAB-SHA256SUMS.txt`, verifies the
checksum, then uses `packaging\publish_google_play.ps1` to upload the same
bytes to `online.igor.iric.obk` and request an immediate **full internal-testing
rollout** (`completed` status). There is no draft-only stop, manual rollout
approval, or GitHub approval gate. Each new release supersedes older internal
releases and drafts, and includes the OBK version and a link to the GitHub release
notes. All approved internal testers become eligible, subject to Google processing,
review and device compatibility; availability is not instantaneous. Production,
other testing tracks and tester membership are never changed.

One-time setup:

1. Create the app and upload its first build manually in Play Console.
   Complete the applicable account, signing, store and policy requirements.
2. In a Google Cloud project, enable the Google Play Android Developer API,
   IAM API, Security Token Service API and IAM Service Account Credentials API.
   Create a dedicated service account; project-wide Editor/Owner roles are
   not required for it.
3. Invite that service-account email in Play Console **Users and permissions**,
   restricted to OBK, with **View app information (read-only)** and
   **Release apps to testing tracks**. Do not grant production or administrator
   permissions. Testing permission covers all testing tracks; this workflow
   further limits operations to `internal`.
4. Create an enabled Workload Identity pool and OIDC provider with issuer
   `https://token.actions.githubusercontent.com` and the default audience.
   Map `google.subject` to `assertion.sub` and `attribute.repository` to
   `assertion.repository`. Restrict the provider with this attribute condition:
   `assertion.repository == 'iricigor/OBK' && assertion.ref == 'refs/heads/main'`.
5. Grant **Workload Identity User** (`roles/iam.workloadIdentityUser`) on the
   service account to only the pool identities whose `repository` attribute
   equals `iricigor/OBK`, using **Grant access using Service Account
   impersonation**. No service-account JSON key is needed.
6. Configure these repository **Actions variables**, not secrets:

| Variable | Value |
| --- | --- |
| `GOOGLE_PLAY_SERVICE_ACCOUNT` | Dedicated service-account email invited in Play Console |
| `GOOGLE_PLAY_WORKLOAD_IDENTITY_PROVIDER` | `projects/<project-number>/locations/global/workloadIdentityPools/<pool-id>/providers/<provider-id>` |

The Google job alone gets `id-token: write`. It generates a short-lived access
token with `https://www.googleapis.com/auth/androidpublisher`, without writing a
credentials file. The job and script require the main-branch Release workflow;
PR validation uses only offline mocks and never authenticates to Google.
Keep the provider restriction and service-account permissions in place.

Missing configuration, authentication errors, checksum/signing/version conflicts,
or Google API failures fail the job without reverting the published GitHub
release or silently skipping Play. Re-run the failed job after resolving the
cause. A full rerun also retries Play for an already-published GitHub version
without rebuilding or replacing assets. A matching uploaded version is reused
only when its SHA-256 agrees. A matching draft or staged release is promoted to
`completed`, retaining its name, localized notes and update priority while removing
staged-rollout-only fields. A matching completed release is left unchanged; a
matching halted release fails rather than silently restarting it. A newer internal
version blocks an older rerun instead of downgrading it. An unexpected duplicate
release assignment also fails without changing the track.

Track changes use a transactional edit; failed or unnecessary edits are
discarded, with a warning if cleanup fails. An ambiguous network failure during
commit must be checked in Play Console before retrying. The app is configured
to send changes for review automatically, so committing this edit may also send
other pending Play Console changes for review. The internal release requests full
rollout, but cannot bypass Google's review or processing. An in-progress review is not cancelled; a
conflict or unsupported review setting is surfaced as an error, not retried
with weaker settings. Avoid editing the app in Play Console during the upload,
since console changes can invalidate an API edit.

Run `.\tests\google_play.Tests.ps1` for focused offline verification. No app
rebuild is required for this workflow-only change. End-to-end authentication and
upload require a trusted main-branch push: check the **Google Play
internal-testing rollout** job, then Play Console **Test and release > Testing >
Internal testing**. Confirm the new release is fully rolled out (not **Draft**),
its version code is `<build ID> + 1`, and older internal releases are superseded.
Use an approved tester account and the track's opt-in Play Store link to verify
installation or updating after Google finishes processing. Internal-only apps
are not discoverable through public Play Store search. No production rollout or
additional manual approval should be requested.
Broader tester invitation and Play installation/update verification remain in
[#115](https://github.com/iricigor/OBK/issues/115).

### Android release signing

The Release workflow builds Windows and Android for the same `1.2.<build ID>`
version. Android's `versionName` is that version and its integer `versionCode`
is `<build ID> + 1` (maximum 2,100,000,000), greater than the preview's code 1
and increasing across all release lines. A new normal build uses the greater
of its Release workflow run number and one above every existing release build
ID, including drafts and recovery bridges. Re-running an unpublished
release preserves its version; published commits are skipped rather than
overwriting historical assets. Keep the Release workflow/run-number lineage
and package ID `online.igor.iric.obk` stable. The change from `cz.obk.reader`
requires a fresh installation but does not reset the version sequence.
The moves from 1.0 to 1.1 and 1.1 to 1.2 do not reset
the build ID or Android version code. A future versioning change must preserve
increasing version codes.

Before building, the workflow verifies the candidate release by exact tag,
since a bulk release-list response can omit a recently published release.
An existing release for this commit is resumed using its confirmed draft/
published state. A candidate reserved by another release, a recovery bridge
or an existing bare Git tag is skipped in favor of a higher unused build ID.
Only an explicit HTTP 404 counts as absence; permission, rate-limit and server
errors stop version selection rather than risking a collision. Published
assets remain protected by the final publication overwrite guard.
If an old run selected a conflicting version, use the new main-branch push
containing this fix to build a fresh release. Rerunning the old workflow still
uses its old version-selection code, and retrying only its publish job cannot
change already-built version codes.

Generate the permanent release key locally with JDK 21 `keytool`. The helper
defaults to `$HOME\.obk-signing\obk-release.keystore`, refuses repository paths
and existing keystores, and prompts for passwords without displaying them:

```powershell
$env:JAVA_HOME = "$env:LOCALAPPDATA\Microsoft\jdk-21"
.\packaging\new_android_keystore.ps1
```

It creates a 4096-bit RSA key named `obk`, in JKS format so separate key and
store passwords are supported, with a 10,000-day self-signed certificate.
No paid certificate or Play Store account is needed. Keep an offline backup
of the keystore, alias, and both passwords before using it for any release.
Losing the key/passwords prevents compatible updates; do not regenerate or
rotate the key as routine maintenance. Git ignores common keystore extensions
as defense in depth, not permission to store keys in the checkout.

Configure repository **Settings > Secrets and variables > Actions**:

| Secret | Value |
| --- | --- |
| `ANDROID_RELEASE_KEYSTORE_BASE64` | Base64 of the complete keystore file |
| `ANDROID_RELEASE_STORE_PASSWORD` | Keystore password |
| `ANDROID_RELEASE_KEY_ALIAS` | `obk`, unless a different alias was chosen |
| `ANDROID_RELEASE_KEY_PASSWORD` | Private key password |

To upload without printing secret values, sign in to `gh` with repository
secret-management access and run this locally. Enter the same passwords used
when generating the key. Never paste them or the base64 in chat, issues, logs,
screenshots, or source files:

```powershell
$keystore = Join-Path $HOME '.obk-signing\obk-release.keystore'
$alias = 'obk'
$storePassword = Read-Host 'Existing keystore password' -AsSecureString
$keyPassword = Read-Host 'Existing key password' -AsSecureString
[Convert]::ToBase64String([IO.File]::ReadAllBytes($keystore)) |
  gh secret set ANDROID_RELEASE_KEYSTORE_BASE64 --repo iricigor/OBK
if ($LASTEXITCODE -ne 0) { throw 'Cannot upload keystore secret.' }
[Net.NetworkCredential]::new('', $storePassword).Password |
  gh secret set ANDROID_RELEASE_STORE_PASSWORD --repo iricigor/OBK
if ($LASTEXITCODE -ne 0) { throw 'Cannot upload store password secret.' }
$alias | gh secret set ANDROID_RELEASE_KEY_ALIAS --repo iricigor/OBK
if ($LASTEXITCODE -ne 0) { throw 'Cannot upload key alias secret.' }
[Net.NetworkCredential]::new('', $keyPassword).Password |
  gh secret set ANDROID_RELEASE_KEY_PASSWORD --repo iricigor/OBK
if ($LASTEXITCODE -ne 0) { throw 'Cannot upload key password secret.' }
```

The reusable Android release workflow accepts secrets only from the release
caller and restricts production signing to pushes to this repository's `main`.
It rejects missing/empty secrets and invalid base64 before building. The key
is decoded only into a unique runner temporary directory and removed in a
`finally` block. Passwords are read from environment variables, then written
without a BOM or newline into temporary files for the Android SDK's `file:`
references; AAB signing does not support `env:` references. Password values
are never passed as literal command-line properties. The password files are
removed with the temporary publish directory, including after failure.
Do not enable diagnostic MSBuild logging or binary
logs on signing builds; do not upload temporary directories or `bin`/`obj`.
Cancellation may bypass cleanup, so production keys are used only on disposable
GitHub-hosted runners, not persistent self-hosted machines.

`packaging\build_android_release.ps1` publishes in Release configuration with
embedded assemblies and no development signing fallback. It cleans prior
Release outputs before building so a retry cannot reuse partially signed files
or skip signing after an environment-password change. It derives the
expected certificate SHA-256 from the keystore, verifies access to the private
key before compiling, and uses `apksigner` to verify
the APK signature and signer, then `aapt2` to check package ID, version name,
version code, minimum API 29, and absence of the debuggable flag. The signer
parser accepts the certificate digest reported by older numbered-signer output or
build-tools 37's per-signature-scheme output; all reported schemes/signers must
use the same expected certificate. Unknown digest formats are errors.
The same publish invocation builds an Android App Bundle with the same package,
version, and permanent signing key. `packaging\verify_android_bundle.ps1` uses
JDK `jarsigner -verify -strict`, trusting only the exported public release
certificate, to reject invalid signatures, unexpected signers, and unsigned
entries. It then uses Google's bundletool to validate the bundle structure
and inspect the base manifest for the same identity/version, minimum API 29,
and non-debuggable application. Bundletool 1.18.3 is downloaded from Google's
GitHub release into a temporary directory and checked against a pinned SHA-256
before execution. This adds a network dependency on that release download;
download or verification failure stops the build rather than skipping checks.
The signing tests reuse this verified download through `-BundletoolPath`.

Only after both formats pass verification does the builder produce:

| Output | Purpose |
| --- | --- |
| `dist\OBK-<version>-android.apk` | Direct installation and existing APK updater |
| `dist\ANDROID-SHA256SUMS.txt` | Unchanged single-entry APK checksum |
| `dist\OBK-<version>-android.aab` | Bundle for eventual Play Console upload |
| `dist\ANDROID-AAB-SHA256SUMS.txt` | Separate single-entry AAB checksum |

Its temporary publish directory is removed.
Existing Debug-only fictional verification data and launch handling are
excluded by compilation; signing tests inspect the compiled Release assembly.

The publisher waits for both platform builds, checks the installer, APK, and
AAB checksums, uploads both Android packages and their separate checksum files
alongside the installer and its unchanged `SHA256SUMS.txt`, then publishes the
draft. Missing AABs or mismatched AAB checksums block publication just like APK
failures. Recovery staging still uploads only the APK and its unchanged checksum;
the shared Android build artifact includes both formats. Missing/invalid
secrets, signing/verification failures, or failed uploads leave the release
unpublished; never bypass a signing failure with a preview APK. Changing secrets
alone does not trigger a release. Configure them before merging this change.

For a local Release build after installing the documented Android dependencies:

```powershell
$env:ANDROID_HOME = "$env:LOCALAPPDATA\Android\Sdk"
$env:JAVA_HOME = "$env:LOCALAPPDATA\Microsoft\jdk-21"
try {
  $env:OBK_ANDROID_KEYSTORE_PASSWORD = [Net.NetworkCredential]::new('', (Read-Host 'Keystore password' -AsSecureString)).Password
  $env:OBK_ANDROID_KEY_PASSWORD = [Net.NetworkCredential]::new('', (Read-Host 'Key password' -AsSecureString)).Password
  .\packaging\build_android_release.ps1 -Version 1.1.47 `
    -KeystorePath "$HOME\.obk-signing\obk-release.keystore" -KeyAlias obk
} finally {
  Remove-Item Env:\OBK_ANDROID_KEYSTORE_PASSWORD, Env:\OBK_ANDROID_KEY_PASSWORD -ErrorAction SilentlyContinue
}
```

Choose an appropriate newer version for an update; example `1.1.47` is not a
version reservation. PR Android checks run `tests\android_release.Tests.ps1`
with a disposable test key, never production secrets. The tests build both formats
for two consecutive build IDs across a major-version transition and check signatures,
versions, checksums, fixture exclusion, missing passwords, incorrect alias/password, signer mismatch,
version mismatch, invalid APK/AAB rejection, and unsigned AAB entries.
Test packages are not published.

An AAB is not directly installable on a phone. To prepare a first Play release,
download the AAB and `ANDROID-AAB-SHA256SUMS.txt` from the same GitHub release,
compare the SHA-256, and upload the bundle manually to the intended internal
testing track after completing Play setup. Both outputs currently use the
existing release key; adding a separate Play upload key is not part of this flow.
Before enrollment, provide the existing app signing key to Play App Signing
if GitHub-to-Play update compatibility is required; matching an upload key alone
is insufficient. Bundle verification does not establish Play policy acceptance,
complete signing enrollment, configure API credentials, or publish to Google Play.
These steps, including the Play-build updater policy, remain tracked in
[#115](https://github.com/iricigor/OBK/issues/115).

Before merge, the user must verify a release-signed APK on Android 10+ and
install a newer APK over it, checking account/offline data preservation and
download checksums. Since production releases run only on `main`, stage the
locally built release-signed APKs and checksums in an **unpublished draft
GitHub release** for pre-merge download verification; do not publish an
unreviewed branch or use a disposable test key for this verification. Confirm
the first actual published release's install/update path afterward as well.
Keep the PR draft until setup and verification are complete.

Switching from a differently signed preview requires uninstalling, destroying
local data and its Android Keystore key. Ordinary release updates preserve
them; do not uninstall to update. Android installation is user-confirmed and
requires allowing installation from the download source. The manual in-app
Android updater is described below. Windows SignPath
activation (#38) is independent and retains its existing behavior.

### Google Play Android updates

Android Settings exposes the installed display version and **Check for updates**.
The button uses Google's `com.google.android.play:app-update:2.1.0` through the
Microsoft-maintained `Xamarin.Google.Android.Play.App.Update` binding. Binding
version 2.1.0.16 is pinned to match MAUI 10.0.110's AndroidX dependencies; newer
bindings of the same Java API currently introduce incompatible AndroidX versions.

`PlayUpdateManager` coordinates an activity-owned client, with focused fake-client
tests independent of Android. A tap queries fresh `AppUpdateInfo`; only an explicit
`UPDATE_NOT_AVAILABLE` response shows **You're up to date**. An eligible flexible
update immediately opens Play consent through `startUpdateFlow`, whose task
returns the consent result. Unknown availability, a disallowed flexible flow,
missing Play/ownership/API support, cancellation, and check/download/install
failures are not reported as no update. Expected native failures are logged
without school data and surfaced as localized status text.

Resume checks also expose confirmed flexible eligibility through
`HasAvailableUpdate`, independently of transient check/consent states.
An orange dot beside sidebar **Settings** and the Settings **Check for updates**
button reflects that shared state, with localized accessibility descriptions.
Opening Settings and declining consent retain the dots. Download/install
transitions and successful checks clearing eligibility remove them; failed
checks retain previous confirmed availability. The activity refreshes the
current navigation indicator, including after language/navigation rebuilds,
without subscribing obsolete sidebar views.

The install-state listener is registered before consent and unregistered when
the activity is destroyed. Downloads belong to Play, not Settings: users can
navigate and read while downloading. On `DOWNLOADED`, Settings and an indefinite
native snackbar offer **Restart to update**. Only this explicit action calls
`completeUpdate`; opening the app or returning to it never accepts consent or
completes installation automatically. `OnResume` queries Play to recover pending
downloads/install prompts, even after process recreation. Fresh listener events
take precedence over older check/consent results. A failed completion keeps the
downloaded update available for retry. Language switching is blocked only during
short check/consent/completion operations, not throughout the background download.

Android no longer has a GitHub update client, APK installer/provider, or
`REQUEST_INSTALL_PACKAGES` permission. There is no installer-source detection or
GitHub fallback. GitHub APKs can still be downloaded and installed manually with
a compatible signing identity/version code; Play App Signing compatibility must
not be assumed. Windows retains its existing GitHub update behavior.

#### Isolated Debug indicator verification

Build an isolated Debug package as in [Android preview](#android-preview), using
`ApplicationId=cz.obk.update.preview`. On a dedicated emulator, launch the
resolved activity with the existing fictional-data flags and an update scenario:

```powershell
& $adb -s <serial> shell am start -n $activity `
  --ez obk_verification true --ez obk_verification_guide true `
  --ez obk_verification_guide_dark false --ez obk_verification_saved_password true `
  --es obk_verification_updates available
```

`available` shows both real indicator views; tapping **Check for updates**
simulates declined consent and retains the dots. `current` and `unavailable`
show no dot, and `failed` simulates a logged check failure without claiming an
update. `download` starts eligible, then simulates immediate download completion
on the check action: dots disappear and the existing **Restart to update**
message appears. `ready` starts with a downloaded update. The restart action
simulates completion only; it never installs or restarts the package.
Force-stop this isolated package before relaunching with a different scenario.
Use `obk_verification_guide_dark true` for native Dark captures.

The fake client is Debug-only and requires both verification flags; it never
constructs a real Play client or performs Play operations. Release builds do
not contain it. Capture actual sidebar/Settings views with the documented
`adb screencap`/`pull` commands and stop the dedicated emulator afterwards.
These fixture checks and guide captures verify OBK's indicators, not real
Play eligibility, consent, download or installation.

#### Internal-track verification

Play Console setup, tester enrollment and rollout belong to #115. Before closing
#134, use the [Google testing prerequisites](https://developer.android.com/guide/playcore/in-app-updates/test):

1. Install a Play internal-track build containing this feature as an opted-in
   tester. Use `online.igor.iric.obk` and the same Play account throughout.
2. Record non-sensitive account/archive availability, then roll out a higher
   version code with the same application ID and compatible Play signing.
   Wait until Play offers it to that tester.
3. Tap **Check for updates**. Decline once and confirm cancellation is distinct
   from up-to-date. Check again, accept, leave Settings and keep reading.
4. Once downloaded, confirm **Restart to update** appears. Background/foreground
   OBK and close/reopen it to confirm recovery without automatic installation.
5. Restart explicitly. Confirm the new installed version, existing sign-in,
   local archive and read status. Also verify offline/check failure and
   unavailable-flow outcomes on an ineligible test installation; no APK installer
   or unknown-source permission prompt may appear.

A debug APK or fake-client test cannot establish Play eligibility or real
end-to-end installation. Do not publish an unreviewed branch, replace the
production signing key or uninstall/reset user data for testing.

#### Temporary Android 1.0 recovery window

The following describes the legacy GitHub updater in older readers, not the
current Google Play update button. It does not migrate between package IDs.

The **Android recovery bridge** workflow is manually dispatched from reviewed
`iricigor/OBK` `main` only. It shares the normal release concurrency queue,
chooses `1.0.<next unused build ID>` across all release lines/drafts, builds
with the existing permanent release key, verifies the APK, and stages only
the APK and `ANDROID-SHA256SUMS.txt` in a **draft** release. It does not publish
or change latest. A retry may replace only that exact marked draft from the
same commit, never a published/unrelated release.

Recovery drafts contain `<!-- obk-android-recovery-bridge -->` in their notes.
Do not remove that marker: while such a bridge is latest, normal publishing
uses `--latest=false` so it cannot silently end the window. Fixed Android
readers use the release list and can discover subsequent normal builds during
the window. Unfixed 1.1 Android readers and Windows readers still use latest,
so their normal update discovery pauses; offer manual normal-release downloads.
Only one GitHub latest slot exists; this is a temporary recovery, not a way
to reach every old device indefinitely.

Recovery history: bridge **v1.0.60** (built from the v1.1.59 commit) was
latest on 30 November 2026; the window closed the same day by restoring
v1.1.59 as latest. The procedure below is kept for possible future use.

Maintainer rollout (separate approval required; do not run as part of PR setup):

1. Verify the fixed reader locally, approve/merge the PR, and wait for its
   normal release. Merging does not stage or publish the bridge.
2. With approval to prepare the production-signed draft, dispatch:
   `gh workflow run android-recovery.yml --repo iricigor/OBK --ref main`.
   Record its actual `v1.0.N` tag and source commit; do not copy illustrative
   build IDs from documentation or reuse an old release tag.
3. Check the draft APK, checksum, signing identity, display version, and
   `versionCode = N + 1`. Verify an old 1.0 reader can select/install it
   in-place without losing accounts/archives. Verify the bridge can select
   a normal build whose build ID exceeds `N`; a pre-bridge normal release
   with a lower Android code is deliberately not offered. Prepare that
   subsequent normal build through an approved main change, not by relabeling
   old APK bytes. Existing older Android certificate-parser limitations may
   still require a manual in-place update on some devices.
4. Agree the window duration and user announcement. With explicit publication
   approval, and no release publisher in flight, run
   `gh release edit v1.0.N --repo iricigor/OBK --draft=false --latest`.
   Keep the marker and all published assets unchanged. Confirm the unauthenticated
   `/releases/latest` response has the bridge tag and exact legacy-compatible
   APK/checksum URLs. Ask 1.0 users to check/install, then check again for a
   subsequent normal build.
5. After approval to close the window, select and verify the actual desired
   normal release and run
   `gh release edit v1.1.M --repo iricigor/OBK --latest` (substitute its real tag).
   Confirm latest now points there and Windows/unfixed 1.1 discovery resumes.
   Leave the published bridge intact. Users who missed the window must
   manually install a newer normal APK over their existing app.

Never uninstall/reset user data, rotate the release signing key, overwrite
published bytes, or mark the bridge prerelease to work around a failed check.

### Transferring an account from Windows to Android

`OBK.Core.CredentialTransfer` moves one remembered account offline, with no
network, cloud service, or pairing. On Windows, **Settings > Accounts >
Transfer to Android** (enabled only when the password is saved) shows a QR
code and three words. Android's **Scan from PC** on the sign-in page scans it,
asks for the words, and only prefills the sign-in form; **Remember
credentials** stays unchecked, and nothing is signed in or saved until the user
taps **Sign in and download**.

- The QR text is `OBK1:` plus base64url of salt (16 bytes), nonce (12), tag
  (16), and AES-256-GCM ciphertext of the account JSON (school address,
  username, password, optional child and school names). The prefix is
  authenticated as associated data.
- The key is PBKDF2-HMAC-SHA256 with 600,000 iterations over the normalized
  words (lowercase, single spaces) and a random salt.
- Words are chosen independently with `RandomNumberGenerator` from the
  [EFF large word list](https://www.eff.org/dice) (7,776 words, CC BY 3.0 US),
  embedded unchanged in `src\OBK.Core\Data\eff_large_wordlist.txt`. Three words
  give about 39 bits. Every displayed code uses new words, salt, and nonce.
- The Windows dialog blurs the QR code after 15 seconds by replacing it with a
  12×12-pixel downscaled, blurred copy, so the code data no longer exists in the
  window. The words stay visible until the dialog closes; **Show new code**
  creates a new code and words. Blurring limits screen exposure only: a
  photographed code remains decryptable by anyone who also has the words, and
  offline guessing is limited only by PBKDF2's cost.
  Words not in the list are rejected before the slow key derivation.
- Android declares the `CAMERA` permission (camera hardware optional) but
  requests it only when the user taps **Scan from PC**; denial leaves manual
  sign-in available. Scanning uses ZXing.Net.Maui; Windows renders the QR code
  with QRCoder.

## Data access plan

### Primary: Bakaláři API

Use the school's Bakaláři API to authenticate and download Komens messages and
attachments directly to the device. No OBK backend is planned for the initial
release.

The official mobile application uses this API, but the references below are
community-maintained documentation, not a guarantee of third-party support:

- [API overview](https://github.com/bakalari-api/bakalari-api-v3)
- [Authentication and token renewal](https://github.com/bakalari-api/bakalari-api-v3/blob/master/login.md)
- [Komens messages](https://github.com/bakalari-api/bakalari-api-v3/blob/master/moduly/komens.md)
- [Endpoint list, including attachments](https://github.com/bakalari-api/bakalari-api-v3/blob/master/endpoints.md)

Validate authentication, message retrieval, pagination, and attachment downloads
against the target school's installation before committing to a stack.

### Fallback: web scraping

If the required API operations are unavailable or incompatible, use an embedded
browser where the user signs in to the school's website. Reuse that authenticated
browser session to extract messages and download attachments into the same
offline store used by the API implementation.

Scraping is a fallback, not the default. Explain API compatibility failures and
let the user choose browser sign-in; do not silently switch on network errors or
invalid credentials. Do not bypass authentication or access controls.

The fallback needs a feasibility check on Windows, including login flows,
session persistence, message pagination, and attachment access. Website changes
may require scraper updates.

## Offline storage and sign-in

- Store downloaded messages in a local database and attachments in private local
  files. Clearly distinguish cached messages from attachments not yet downloaded.
- Save the school URL and username in local account settings.
- Prefer retaining a refresh token in OS-backed secure storage rather than
  retaining the password. Ask the user to sign in again when renewal fails.
- The Windows client offers opt-in remembered credentials. It encrypts the
  password in the local database using current-user Windows DPAPI protection.
  API tokens are used in memory only.
- Protect persisted browser sessions as credentials too. Never put credentials
  or tokens in logs, exports, or the repository.
- Decide how to protect cached messages, attachments, and device backups before
  release; credential protection alone does not encrypt the offline archive.

Sync while the application is open initially, with a visible last successful
sync time and explicit errors. Offline reading must remain available when the
network or authentication is unavailable.

For read-only behavior, avoid sending, confirming, hiding, deleting, or marking
messages as read on the server. Verify that API retrieval and browser scraping
do not implicitly trigger these actions. Keep any local reading state separate.

## Implementation phases

1. Verify API compatibility and read-only behavior with a target school account.
   Assess browser scraping if required API capabilities are missing.
2. Choose the Windows implementation stack, considering future desktop and
   mobile support as well as embedded-browser and secure-storage requirements.
3. Build the Windows client: sign-in, message synchronization, attachment
   downloads, offline reading, and clear sync/error status.
4. Add the browser-based fallback, sharing the offline data model with the API
   path. Verify its read-only behavior before enabling it.
5. Extend to macOS, Linux, Android, and iOS after the Windows release.

Keep data retrieval, offline storage, and presentation separable without
building platform-specific implementations prematurely. Each future device
should authenticate independently. Cross-device archive synchronization is not
part of the initial scope, and mobile background synchronization must not be
assumed to be reliable.

## Windows API connection tester

A small Python/Tkinter prototype is available in `tools\api_probe.py`. It does
not select the production application's technology stack. It needs Python 3.10
or later with Tkinter and has no third-party dependencies.

From the repository root, run:

```powershell
python .\tools\api_probe.py
```

Enter the school base URL, username, and password in the local window, then
select **Sign in and test API**. Do not share credentials or tokens in chat.
The tester checks API discovery, uses the community-documented
`client_id=ANDR` password login, and requests the first page of received Komens
messages. It shows only the API version, token lifetime if supplied, and counts
of messages and attachment references. An empty inbox is a successful response.

Credentials, tokens, and message content are not saved or logged. The password
field is cleared when the request starts. Sensitive values exist in process
memory during testing; Python cannot guarantee their immediate erasure.
Requests require valid HTTPS and do not follow redirects.

Opening the school's normal login page in the default browser does not provide
this tester with an API token. Although the target school advertises
authorization-code/PKCE support, a browser callback flow would need an approved
client registration and redirect URL. Such approval is not available for this
project, so the prototype uses direct API login instead. That login may still
be rejected; the tester reports failure rather than bypassing access controls.

The tester does not download attachments, verify all pagination, or establish
that message retrieval has no implicit read-state side effects. It never calls
the message modification endpoints. These remaining checks are required before
building the offline client.

This historical tester remains an optional development tool, not part of the
production app, installer, or validation/release pipelines. Run its mocked
tests without school credentials:

```powershell
python -m unittest discover -s .\tools -p "test_api_probe.py"
```

## Windows desktop client

### Validation optimization

Validation runs .NET tests and installer verification in parallel Windows jobs.
Both cache NuGet packages using the SDK configuration and project manifests as
the cache key inputs; builds still restore dependencies on cache misses.
Release publication waits for both jobs to succeed.

Validation installers use `lzma2/fast` compression, retaining all published-app,
install/start/uninstall, and legacy-directory cleanup checks. Release and local
builds retain the default `lzma2` solid compression. Validation installers may
be larger; they are verification artifacts, not release assets.

The installer build logs application publish and installer compilation times
separately. Compare job timings on cold- and warm-cache CI runs to measure gains;
parallel jobs duplicate some build work and may use more runner minutes.

Run the three-pane application from source with the .NET 10 SDK:

```powershell
dotnet run --project .\src\OBK.App\OBK.App.csproj
```

The installed application does not require any development tools.
On first start (when no account is known), a login popup searches the bundled
school directory by school name,
town, or school-specific URL text. Once fewer than seven schools match, selecting
one confirms the school in a summary card. Users can also enter the school's
website manually. Credentials remain hidden until the school is confirmed.
The popup then asks for username, password, and an optional child name. The
child name is shown in the left column instead of the school name when supplied.
Changing the selected school clears the account-specific credential and child
fields so they cannot be reused unintentionally.
**Remember credentials on this Windows account** is off by default. Each
remembered school and username is saved as its own encrypted profile. Accounts
used without remembering the password are also retained in encrypted account
history, so they can be recognized and selected later. The
initial login and **Add child** flow list previously used accounts;
the list collapses while a school search is active, so up to six matches fit
without scrolling. Choosing one restores its username and optional child name;
passwords are filled only for explicitly remembered profiles. Choosing or
searching for a different school starts with blank account fields.
Later starts open the remembered scope (**All children** or the last used child's
offline archive) without signing in; the
popup appears only from **Add child**, or from **Refresh** when a password is
needed. Signing in happens only when **Refresh** or **Sign in and sync** is used.
The action footer stays visible while the form scrolls, with **Read offline**
separate from **Sign in and sync**.

The Fluent workspace has three columns: child/folder navigation, a virtualized
message list, and a reading pane. The left column lists every known child or
school account; clicking one opens its offline archive for the current school
year without network requests. With two or more children, **All children** comes
first, shown with overlapping avatars of up to three children. It merges every
child's archive for the current school year into one set of folders, like the
Android default scope. The chosen scope is remembered; without a saved choice,
two or more children start in **All children**. **Add child** opens the account picker.

A message is new when it is in **Inbox** or **Noticeboard** and has not been
opened on this PC; **Sent** and **Excuses** are never new. Windows and Android
share this rule and the encrypted per-account `opened_messages` table: the first
load of an account's archive records its existing messages as opened, so only
later arrivals are new. The school's read state is no longer shown and is never
changed. Blue badges on the children and folders count new messages; **All
children** sums its children, and folder badges follow the current scope. Totals
appear in the list caption, for example `7 messages · 3 new · All children`
(searches show the match count instead). New rows show a dot, a semibold subject,
and an accent-colored date. Clicking a message, selecting it with the keyboard,
pressing Enter or Space on the selected message, or opening it from a related
link marks it opened. The automatic selection when a folder opens, the list
refreshes, the scope changes, or search results change does not.

Each list item has two lines: subject and date, then the sender (or recipient in
Sent). In **All children**, rows also show the owning child's avatar, the second
line reads `Child · Sender`, and the reading pane's metadata adds `Child: <name>`.
Attachments, related messages, and related links always use the owning child's
account and archive. Sent excuses, identified by the API message type `OMLUVENKA` (not by subject
text), appear in a separate **Excuses** folder after **Sent** instead of in Sent,
and carry an **Excuse** badge. The search box filters the current folder
live by subject, contents, sender/recipient, and sent date (for example
`3.11.2026` or `2026-11-03`), ignoring case and diacritics; every word must
match. **Sort** orders by date (newest first), sender, or subject; **Group**
groups by date (Today, Yesterday, This week, This month, then months), sender,
or subject, ignoring Re:/Odp:/Fwd: prefixes. **All children** also offers
**Child** grouping; switching to a single child replaces it with no grouping.
Click a group header to collapse or expand it;
groups expand again when the list is re-sorted, searched, or reopened.

Above the message body, **Possibly related** links possible previous and next
messages across Inbox and Sent of the same child, oldest first. Each shows its
day relative to the selected message and the sender (**From: you** for Sent).
For a message received today, the days count back from today: Today, Yesterday,
then `N days ago`. For an older message, they count from its own date:
`N days before`, Same day, or `N days after`. Today and Same day include the
time, for example `Same day 11:40`. Days are local calendar dates;
Czech and Ukrainian use their plural forms. The exact date and time appear in
each link's tooltip and accessible name. When a side has several, they are
numbered outward from the current message, for example Previous (2), Previous (1). Komens lists do not expose reply
links, so this is a heuristic: subjects must share enough words (prefixes,
case, and diacritics are ignored, so an added or changed middle part such as
"Hodnocení / Evaluation" still matches) and the other person must match. Matches
may be wrong or incomplete; selecting one opens it in its folder. When three or more
messages share the subject and person (for example repeated excuses), a link also
needs similar body text, or must be the adjacent message from the other side
(Inbox vs Sent) with no same-subject message from the selected message's side in
between; otherwise nothing is shown rather than a guess.
Selecting a message never marks it read on the school server or sends any request.
Switching folders restores the last selected message in that folder for the
current app session. On a first visit, or if that message is no longer present,
the newest message by sent date is selected and scrolled into view. Empty
folders remain unselected. Selection memory resets when changing children, the
**All children** scope, or school years; it is not saved when the app closes.
Drag the dividers to resize the sidebar, list, and reading pane. Dragging the
sidebar narrower than about 140 pixels, or using the arrow button at its bottom,
switches it to icons only (names in tooltips); the arrow expands it again. The layout
adapts down to an 880-pixel-wide window while retaining all three columns.
Decorative dividers and spacing separate **Noticeboard** above the
**Inbox / Sent / Excuses** group and **Marks / Absences / Events** below it in both expanded and
icon-only navigation, in either theme.
The Sent folder is for reading previously sent messages, not composing or
sending new ones.

The sun/moon button switches **Light** and **Dark** immediately, including
message text, login controls, menus, and window chrome. **Settings > Appearance**
offers the same choice; both stay in sync. The choice is saved
per Windows account in `%LOCALAPPDATA%\OBK\appearance.json` and restored on
startup. It contains only the theme, reading size, list density,
**All children** scope choice, **Always refresh all children**, refresh interval,
and grade-estimation preferences (shared and hashed child overrides),
not credentials or archive data. Older settings files default the new preference
to off.

**Settings**, at the bottom of the sidebar, replaces the message list and
reading pane with Windows 11-style sections that start collapsed:

- **Appearance**: Light or Dark theme; **Reading size** (Small, Medium, Large)
  scaling the message list and reader text; and **Message list density**
  (Compact, Relaxed) for row spacing. Medium and Relaxed match the original look.
- **Refresh**: **Always refresh all children**, off by default. When enabled,
  manual refresh updates every known child even in a single-child view.
- **Grade estimation**: default-enabled minus-grade estimation with a 0.50
  offset, editable from 0.01 to 0.99 in 0.01 increments, and a conversion preview.
  Optional per-child mode starts off and retains child overrides when disabled.
- **Accounts**: each known child or school, with **Rename** for the optional
  child name (empty shows the school name), and **Save password**, or
  **Change password** and **Clear password** when one is saved. Saving or
  changing a password signs in to the school once to verify it; nothing is
  saved if sign-in fails. Clearing keeps the account and its offline archive.
  None of these actions change the active child.
- **About**: installed version, update status, **Check now**, and a **GitHub
  repository** link that opens the project in the system browser.

Android **Settings** also includes the **GitHub repository** link below its
app-update controls. Neither platform contacts GitHub for this link until it is
activated.

**Back to messages**, or choosing a folder or child, returns to the messages.
The title bar retains native dragging, resizing, caption controls, and Windows
11 maximize-button snap layouts. The active child is highlighted in the left column. **Add child** opens the previously used account picker directly.
Closing the picker returns to the current school unchanged; the active account
changes only after **Sign in and sync** or **Read offline**.

**Refresh** synchronizes the selected child, or every known account in
**All children**. Enabling **Settings > Refresh > Always refresh all children**
overrides the single-child scope on both platforms; Android scheduled checks
continue to check all children regardless of this preference.
Targeted accounts with remembered passwords synchronize one after another,
then the visible archive reloads. Targeted accounts without a saved password
are listed in the status bar; the sign-in dialog opens for the current
account if it needs a password, or for the first account if none could refresh.
**All children** has no current account, so it opens the dialog only when no
account could refresh. In that scope, the status bar shows the number of
children, the oldest last synchronization, and any children whose archive has
not been downloaded yet.
A failure for one account is reported and does not replace its offline archive
or stop the others. Saved credential
profiles and account history remain available; no offline archive is removed.
Sync progress and errors appear in the header/footer without blocking offline
reading.

The first synchronization fetches every page in all three folders for the
current school year: September 1 through August 31, based on the device's current
date. For example, November 2026 selects 2026/2027. Subsequent syncs retain cached
messages and query each folder from its newest cached sent timestamp, inclusively.
This small overlap catches messages sharing the same timestamp and merges them
by ID rather than duplicating them. Empty folders still query the whole year.

Incremental sync cannot discover backdated messages, older edits, changes to
read/hidden status, or messages removed from the server: there is no documented
change-feed API. Sync filters returned messages to the current school year and
paginates to an empty page even if the server caps page size. Hidden messages
are excluded. Repeated pages and failed requests are reported, not treated as
complete synchronization. Each network request that receives no response within
10 seconds, or fails to connect, is retried once; HTTP errors such as a rejected
sign-in are reported immediately without a retry.

Synchronizations are cached in `%LOCALAPPDATA%\OBK\obk.sqlite3`,
separately for each school URL, username, and school year. Refresh does not
replace the previous archive if any download fails. Initial sign-in saves all
messages before attachments, so a later attachment failure keeps those messages
readable and reports missing files separately. **Read offline** opens the
selected account's existing cache without making network requests.

Sync also downloads every unique attachment referenced by these messages,
across Inbox, Sent, and Noticeboard. A complete cached attachment is reused by
school URL, username, and attachment ID, including during a full message refresh.
Files are streamed into encrypted database chunks; incomplete downloads roll
back instead of appearing available offline. Completed attachment downloads
survive a later sync failure and are reused on retry.

Saved credentials, cached messages, and attachment data/metadata are encrypted with Windows DPAPI,
scoped to the current Windows user. Account indexes (school URL and username),
school name, and sync timestamps are database metadata, not encrypted.
Credentials are never stored as plaintext or logged. Immediate erasure of
sensitive managed process memory is not guaranteed. DPAPI is not protection against
software already running as the same Windows user, and another Windows account
cannot simply copy the database and decrypt it.

Message HTML is rendered as inert, selectable text with basic formatting.
Scripts and embedded resources do not run and external images are not fetched.
Links with absolute `https`, `http`, or `mailto` destinations, plus bare URLs in
the text, are clickable and open in the default browser or mail app; hover to
see the destination. Scheme-less `www.` links are treated as HTTPS rather than
resolved against the school's site. Other destinations (relative,
`javascript:`, `file:`) are shown as plain text.
Attachment cards above the body show filenames, human-readable sizes, and an
offline-cache indicator. Clicking a cached card immediately opens supported
document, image, text, or ZIP files in the default Windows viewer, without an
additional OBK confirmation. Windows downloaded-file protection still applies.
Other file types can be saved, but are not launched directly.

Hover over a card (or focus it with the keyboard) for **Open** and **Save as...**.
Right-click for those actions and **Open folder**, which creates a decrypted
copy and selects it in Explorer. Drag a cached card onto Desktop/Explorer to
copy the file there; decryption runs in the background before the Windows drag
starts, so keep the mouse button held while a large file is prepared.
More than four attachments initially show three cards and a **+N more** toggle.
**Save all** becomes available when every attachment is cached; choose a folder
to export them. Duplicate attachment filenames receive numbered suffixes, and
replacing existing destination files requires confirmation.

Opening creates a decrypted copy in `%LOCALAPPDATA%\OBK\opened` that remains
on disk so external viewers can keep using it. **Save as...** writes a decrypted
file to the location you choose. Opening a folder and dragging also leave source
copies in the local `opened` directory. These copies are outside the encrypted cache;
delete them when no longer needed. Copies receive Windows' Internet-zone
marking to retain downloaded-file security prompts. Only open files you trust,
even if they came from school.

### Inline PDF previews

Windows and Android Settings have a per-installation **PDF previews** preference:
**First page** (default) or **Full document**. Pages appear below message text,
fit the message width with their original aspect ratio, and show their position
in the document. Full document uses the message's existing scroll area, with
only viewport-intersecting pages materialized; offscreen page images are released.
There is no separate reader, PDF zoom, text selection/search, form filling,
annotation, or PDF password prompt. Existing external attachment actions remain
available when a preview fails.

Both platforms read the existing account-scoped, integrity-verified encrypted
cache. Previews never download attachments or export plaintext PDF/page files.
Windows uses `Windows.Data.Pdf` and random-access memory streams. Its WPF/test/
capture projects target the Windows 10 SDK (`net10.0-windows10.0.19041.0`) while
retaining .NET 10's Windows 10 1809 minimum. On Android 11 (API 30) and later,
`PdfRenderer` reads the verified bytes from a seekable `Os.memfd_create`
descriptor, without an AppFuse callback or a plaintext preview file. On Android
10 (API 29), inline PDF previews are unavailable; Open and Share still work.

PDF input is limited to 20 MiB and 10,000 pages. A document whose laid-out height
exceeds 16 million device-independent units is rejected rather than truncated.
Each platform serializes PDF parsing/render batches on a background worker,
with native documents/streams/descriptors scoped to that operation. Output is
limited to a 2,048-pixel longest edge and an aggregate eight-million-pixel page
image budget divided across PDF attachments and visible pages (up to 32 MiB of
retained RGBA pixels, in addition to the existing JPEG/PNG budget). Encoded
buffers, native parser allocations, and transient decoded images are additional
memory; this is not a bound on total process memory. Views coalesce viewport
updates, cancel obsolete requests, and reject results after navigation,
mode/width changes, or a changed visible-page range.

Rendering uses OS-native parsers inside the app process, not a new sandbox or
security boundary. Cancellation is checked between native calls; it cannot
interrupt a hung native parser. Documents can still be expensive or malicious;
the input/output limits do not prove that native parsing has bounded CPU or
memory cost. A password-protected, corrupt, unsupported, or resource-limited PDF
shows a localized failure and keeps external Open/Save/Share available.

The shared fictional PDF generator and Windows native/reader tests cover both
modes, variable page sizes, first/last-page rendering, password/corrupt rejection,
bounded viewport materialization, settings persistence, and hidden-view cleanup.
For Android, use an isolated Debug package and launch with
`--ez obk_verification true --ez obk_verification_pdfs true`. It creates a
40-page fictional document plus protected, damaged, and missing attachments.
On API 30+, it checks repeated native first/last-page rendering, cancellation,
failures, and absence of preview files. On API 29, it checks that the decoder
is disabled. Results are logged under `OBK.Verify`. Verify both API levels and
the attachment actions; on API 30+, change **PDF previews** in Settings and
return to the message to verify both modes. All PDF verification hooks/fixtures
are excluded from Release.

### Existing Python-client archives

The .NET client uses the same database path, table schema, JSON field names,
DPAPI current-user scope, and encrypted attachment chunks as the former Python
client. Existing messages, attachments, remembered credentials, and account
settings are read in place; no destructive migration or redownload is required.
Account URL spellings remain unchanged to preserve archive lookup keys.
Unknown message and attachment fields are retained when saving.
Close the old client before upgrading, and use the same Windows account.
Unreadable or damaged data produces an explicit error, never a plaintext fallback.

The client does not call read-receipt,
confirmation, hide, delete, or send endpoints; server-side effects of list
retrieval still need independent verification.

## Windows installer and releases

Download `OBK-1.1.N-windows-x64-setup.exe` from this repository's
[GitHub Releases](https://github.com/iricigor/OBK/releases). The installer bundles
the self-contained 64-bit .NET/WPF app, SQLite, an inert HTML parser, and
dependency licenses. Windows 10 or later is required; users do not need Python,
Tkinter, or .NET installed separately. Installation is per-user, normally under
`%LOCALAPPDATA%\Programs\OBK`, with a Start-menu shortcut. It does not change
PATH or file associations.

Current installers are **unsigned** while SignPath enrollment is pending.
The [code signing policy](CODE_SIGNING.md) describes opt-in production signing,
signing roles, privacy, and enrollment. Windows or SmartScreen may warn about an
unknown publisher; signing does not guarantee all warnings disappear.
Verify the download's origin and compare its SHA-256 hash with the
release's `SHA256SUMS.txt` before deciding whether to run it:

```powershell
Get-FileHash .\OBK-1.1.0-windows-x64-setup.exe -Algorithm SHA256
```

Reinstalling a newer version upgrades the same application directory and removes
the old bundled Python `runtime` and `app` directories if present.
Uninstalling removes the app and its private runtime but deliberately preserves
`%LOCALAPPDATA%\OBK`, including the encrypted archive and any decrypted opened
copies. Delete that data separately only if you intend to lose it.
Close OBK and external attachment viewers before upgrading or uninstalling.

### Pipeline behavior

Pull requests targeting `main` run **Validation** on Windows: .NET mocked API,
cache-format compatibility, DPAPI and attachment tests,
an installer build, and silent install/start/uninstall verification. The
`windows-installer` workflow artifact contains the installer and its checksum
for manual verification; PR artifacts use placeholder version `1.2.0` and are
not published releases. The same validation supports GitHub's merge queue.

After each push to `main` (including a PR merge), **Release** repeats those
checks and publishes the installer only after they pass. Releases are numbered
`v1.2.<build ID>`, where the build ID is at least the **Release** workflow's
continuing run number and exceeds all existing release/draft build IDs
(earlier releases used `v0.1.N`, `v1.0.N` and `v1.1.N`). A recovery bridge reserves its
own build ID; the following normal release must use a higher one. The
minor-version bump does not reset that counter. The tag targets the exact
validated commit, not whichever commit happens to be latest on `main`.
Release runs are serialized with a queue of up to 100 pending runs so multiple
merges do not compete for a version; GitHub does not guarantee dispatch order.
Direct pushes to `main` also trigger releases.

When `SIGNPATH_ENABLED=true`, release builds request manually approved SignPath
signing for OBK-owned binaries, compile the installer from that signed stage,
and request installer signing. Final signatures and installed binaries are
verified before the smoke test and checksum generation. Missing configuration
or signing failures block publication instead of falling back to unsigned
artifacts. PR/local builds remain unsigned. See the
[configuration and verification instructions](CODE_SIGNING.md).

Publication creates a draft release, uploads both assets, and only then makes
it public. Retry a failed run from the Actions UI: a draft for the same commit
is resumed, while an already published release is not duplicated. A failed
build does not create a release. Do not manually repurpose pipeline tags or
change their target commits.

For the 1.2 series, `docs/release-notes/1.2.md` supplies the cumulative grouped
review since the first 1.1 release, v1.1.48. Its marked highlights block is
substituted with the exact release version, validated at 1-500 characters, and
used verbatim as English Google Play What's new for newly created rollouts.
GitHub prepends the same highlights and detailed notes to generated incremental
notes, once per draft. Retries preserve existing manually edited Play notes and
completed releases. Missing/invalid 1.2 notes or failed GitHub notes updates stop
publication rather than silently publishing incomplete text.

Validation starts automatically; branch protection and mandatory merge checks
are intentionally not configured. Review the
**windows / Tests and installer smoke test** result before merging.
Release validation still prevents a failed build from being published.
Enabling Actions and allowing the release workflow `contents: write` are
necessary. Its version-selection
job needs write permission to see unfinished draft releases for retries;
the publication job uses it to create releases and upload assets.

### Local build and verification

Local Windows builds (Debug or Release, including local installers) show an
orange diagonal **DEV BUILD** ribbon in the top-right corner below the window
controls, with the UTC build time. It overlays the reader and Settings on a
higher z-order without moving or resizing their content. Only the diagonal
strip intercepts clicks; the rest of its transparent corner area remains
click-through. Click it, or focus it with Tab and press Enter/Space, to hide
it until the process exits. It returns after relaunch and uses system colors
in high contrast. Window controls are unchanged.

The desktop project stamps `LocalBuild=true` and the actual UTC `BuildTimestamp`
as assembly metadata, independently of compiler configuration or signing.
CI installer builds explicitly pass `-LocalBuild:$false`; official releases
(signed or unsigned) and CI validation installers have no ribbon.
For a release-style source build, use `-p:LocalBuild=false`. A repeatable build
can override the ISO 8601 timestamp with an explicit offset or `Z`, for example
`-p:BuildTimestamp=2026-11-22T14:00:00Z`. The installer script accepts the same
override as `-BuildTimestamp`. Invalid metadata fails explicitly rather than
displaying a fabricated timestamp. Android and PR/test-specific labels are
outside this feature's scope.

Development runs from source using the .NET command above.
To build an installer, install the .NET 10 SDK and Inno Setup **6.7.4 or later**.
Older compilers are rejected by the installer script. The installer follows
Windows' light/dark appearance and retains OBK's existing app icon.
From the repository root:

```powershell
dotnet test .\tests\OBK.Tests\OBK.Tests.csproj -c Release
.\packaging\build_installer.ps1 -Version 1.1.0
.\packaging\verify_installer.ps1 -Installer .\dist\OBK-1.1.0-windows-x64-setup.exe
```

For a non-default compiler location, pass `-Iscc "C:\path\to\ISCC.exe"` to the
build script. Build output is under `dist`, which is not committed.
CI downloads Inno Setup **6.7.4** from its official GitHub release, verifies the
pinned SHA-256 checksum before installing it portably in the runner's temporary
directory, and explicitly passes that compiler to the build script rather than
using the runner's preinstalled version. Compiler upgrades require updating both
the download URL and checksum in `.github\workflows\windows-build.yml`.
This checksum verification does not sign OBK or remove SmartScreen warnings;
the existing optional SignPath signing flow is unchanged.
The script uses `dotnet publish -c Release -r win-x64 --self-contained true`.
The published app, README, MIT license, code signing policy, and dependency
license texts are packaged; Python
tools, user data, and repository tests are excluded. NuGet restore and license
downloads need internet access at build time, not for offline reading.

The signing workflow uses `-PrepareOnly` to publish and smoke-test the stage
without compiling an installer, then `-CompilePreparedStage` to compile after
replacing only the three OBK-owned binaries with verified signed copies.
The latter rechecks product/version metadata and smoke-tests the prepared app
without republishing and discarding its signatures. These modes are mutually
exclusive; neither mode is needed for a normal unsigned local build.

The app's `--smoke-test` mode creates and destroys the offline window, checks
SQLite initialization, Windows DPAPI, and synthetic message rendering, then exits.
It uses a temporary database and never opens the real archive or contacts a
school. `--smoke-result` optionally writes a machine-readable result plus PNG
snapshots of the reader in each supported translated language at every reading
size, the corresponding sign-in window, and minimum-size/theme states, for
verification of the installed executable. Errors fail the process rather than
reporting success. Installer verification uses a unique directory and uninstall
registration, without creating shortcuts or changing an existing OBK install.
The smoke test also drives the real sign-in/reader controls with an isolated
HTTP fixture, checking success during foreground message loading, the explicit
1/17 handoff, live 3/17 attachment availability, and completion without resetting
the selected message. Optional snapshots include these light/dark states.

For manual verification, run the installer normally, launch **OBK** from the
Start menu, and confirm the login popup appears. Use **Read offline** without
credentials to check startup, then close the app and uninstall it. No existing
Python or separately installed .NET runtime should be needed.
