# Marks

Implemented in #94, tracked by #93. Windows and Android have native
marks screens; maintainer verification against a real school is still required.

## Agreed behavior

Windows and Android offer **Subjects** and **All marks** views, scoped
to one child or all children, with search and assessment details. The feature
preserves OBK's existing message navigation and light/dark appearance.

Marks are downloaded read-only when the account has the `ShowMarks` right,
then stored locally with the same encryption as other archived data. A failed
refresh must preserve the last successful snapshot and report the problem.

Subject averages and textual grades come from the school API. Points-based
assessments remain distinct, and a missing weight is not replaced with an
invented value. Teacher IDs are not presented as verified teacher names.

When an assessment's school-supplied mark text explicitly contains `%`, that
percentage takes precedence over its points metadata in assessment lists and
chart labels. Genuine points scores and ratios such as `85/100` retain their
points display; this presentation rule does not change subject averages.

New or changed assessments are detected locally after an initial baseline.
Opening assessment details acknowledges that version locally, without writing
confirmation or read state to the school.

## Grade visualization (#97)

Implemented for #97 (Variant 2 design) and verified by the maintainer on Windows
and Android.

- **Eligibility:** per subject. A subject is visualised only when it has a
  valid 1–5 average (school-supplied, or calculated as below), at least one
  assessment has a supported numeric grade, and no assessment uses an integer
  outside 1–5 (which suggests another scale). With estimation enabled, `1-`
  through `4-` (also written with `−`) use the configured offset below.
  Points and other textual/modified grades remain unsupported.
  Ineligible subjects keep the plain average text.
- **Subject gauge:** the summary row shows the average and assessment count;
  below it a 1,00–5,00 scale split into grade bands at
  1,50 · 2,50 · 3,50 · 4,50 (half-down: exactly 2,50 belongs to band 2). The band
  containing the average is emphasised and shows its grade digit; a pin marks
  the exact value.
- **Calculated average:** when the school supplies no average (blank or a
  placeholder without digits), OBK calculates the weighted mean only if every
  contributing assessment has a supported grade with a known weight (zero weights
  count as no contribution, even for unsupported text). The value is marked with `*`; hovering (Windows)
  or long-pressing (Android) explains it is calculated. Otherwise it stays `—`.
- **Timeline:** one bar per assessment at its date (with month dividers),
  coloured by grade, height scaled to the subject's largest weight. Weight
  (`×3`) is shown inside the bar near its top, or just above short bars, and
  the original grade text below; zero weight shows a thin `×0` stub, and a
  missing weight or non-numeric grade a hatched outline. Nearby bars are nudged
  apart and bars narrow to fit the width; labels are omitted when bars become
  too narrow. Clicking or tapping a bar opens that assessment, which is
  outlined while selected. On Windows, hovering a bar or an assessment row
  highlights its counterpart.
- **Assessment list:** follows the **Compact / Relaxed** list-density setting;
  Relaxed keeps the original spacing. On Windows the subject header, summary,
  gauge and timeline stay fixed while only the assessment list scrolls.
- **Overview (Windows):** with no subject selected, the details panel shows each
  child's overall gauges and every subject with its value and a compact gauge;
  choosing a row opens that subject.
- **Percentage subjects:** subjects graded only in points get a continuous
  gauge from 100 % (left, grade-1 green) to 0 % (right, grade-5 red), using the
  same colours as the grade bands, with a pin at the percentage and no 1–5
  bands. The school's percentage is used when supplied; otherwise
  OBK calculates total points / total maximum points, but only if every
  assessment has known earned and maximum points (from `MaxPoints` or an
  `x/y` points text). Calculated values carry `*` with an explanation. A school
  average written with `%` also uses this gauge when points are mixed with
  other marks; OBK calculates a percentage only for all-points subjects.
- **Percentage charts (Windows and Android):** subject **Bars** use a fixed
  0–100% height scale and continuous colours from red (0%) to green (100%).
  School percentage labels take precedence for individual bars; otherwise
  earned/max points determine height. Status-only entries such as S/N remain
  selectable hatched bars, and every assessment stays in the list. Subjects
  mixing points/percentages with ordinary numeric grades do not get percentage
  charts; no grade conversion is assumed.
  **Graph** reconstructs cumulative earned / cumulative maximum points × 100,
  grouping assessments by their own calendar date. Larger maximum-point totals
  therefore contribute more; ordinary assessment weights are not applied.
  Every assessment needs valid earned and maximum points: percentage text alone
  does not establish its contribution. Missing/invalid points or a final result
  outside the school's displayed rounding precision make history unavailable;
  the graph's information button explains why. Without a school percentage
  average, history is labeled unchecked. The axis stays at 0–100%, with higher
  percentages at the top. This reconstructs current data, not past school-displayed
  averages. Child-wide charts remain limited to compatible 1–5 subjects.
- **Overall percentage:** children with any percentage subject also get a
  compact continuous overall gauge: the unweighted mean of those subjects'
  percentages (school-supplied or calculated), labelled as calculated.
- **Overall gauge:** above the subject list (Subjects view only), each child's
  unweighted mean of eligible subjects' school averages, labelled as calculated
  and kept separate from school-provided values. Children are never combined.

Shared rules and chart geometry live in `GradeScale`/`GradeChart`
(`OBK.Core/GradeChart.cs`); Windows (`GradeChartView`, WPF) and Android
(`GradeChartView`, MAUI `GraphicsView`) only map chart inks to theme colours.
Screen readers get summary names; individual grades and weights remain in the
assessment list.

Average-history lines and point markers use the existing theme's mark colors:
1.00 green, 5.00 red, with gradual transitions through the intermediate grade
colors. Color follows the average value, not elapsed time or the graph's
visible axis range. Numeric labels and accessible summaries remain available
without relying on color.

## Overall average modes (#158)

Use the **Semester end** checkbox beside the overall results in Marks.
Android also has it on the separate child overview page. Unchecked (the default) shows
**Current average**; checked shows **Semester-end estimate**. The choice is
saved per device and shared by all children and both screens.

On Windows, the checkbox appears only in the left Marks pane; the right
overview follows it without a duplicate control. Android keeps a checkbox on
each of its separate Marks and child overview pages.

On Android, tap the info button beside **Semester end** to read the calculation
explanation in a dialog; it is no longer shown below the checkbox. Opening or
dismissing the explanation does not change the selected mode. On Windows, the
same explanation remains available in the checkbox tooltip.

Current average takes the unweighted mean of eligible subject averages.
Semester-end estimate first rounds each subject average to a whole grade, then
takes the unweighted mean. Midpoints round toward the better grade:
`1.50 → 1`, `1.51 → 2`, and likewise at `2.50`, `3.50` and `4.50`.
For `1.42, 2.18, 1.20`, current mode gives `1.60`; semester-end mode uses
`1, 2, 1` and gives `1.33`.

Both modes use the same school-supplied or calculated subject averages,
including enabled minus-grade estimates. Missing and incompatible values stay
excluded, never zero-filled. This is an estimate for the loaded current period,
not official report-card grades; teacher-assigned grades may differ.
Subject averages, percentages, child separation and history remain unchanged.

In Semester-end estimate mode, eligible subject rows in Marks and child
overviews show the rounded single-digit grade to the left of the original
average. The rounded grade uses the same theme-aware colors as the chart bars,
from green 1 to red 5, and is enlarged visually without changing row height;
only rounded grade **1** is bold, while grades 2–5 use normal weight;
the original average is
smaller and uses muted theme text. For example, `2.80` appears as **3** `2.80`.
Tooltips/accessibility descriptions identify both values as an estimate and
the current average. Current mode, individual assessments, percentage subjects
and unsupported/missing grades keep their original presentation.

The Windows overview's top title names the child when showing a single child.
It does not repeat that title or the reconstructed-average summary below the
upper overall gauge. The header omits the school-provided Period dates and
explains history coverage as, for example, **Average history uses 10 of 11
subjects. Assessments skipped: 9.** Skipped assessments are counted only within
the subjects used in the history calculation. Semester metadata remains in
stored data and detailed history information. Multi-child overviews retain child section headings, and
history graphs and their information remain available.

## Mark simulation (#191)

On an individual subject, **Simulate** is a third chart mode beside **Bars** and
**Graph**, independent of **Semester end**. It shows the same bar chart in the same
place plus one hatched gray bar dated tomorrow: the hypothetical mark. Like the
other bars, its height follows its weight and its label shows the chosen mark
(`?` until one is chosen). The mark and weight controls appear directly below the
chart, followed by a highlighted **With your additional mark** card showing
current → simulated average and semester-end estimate; the simulated grade uses
the grade colors. The assessment list is hidden while simulating. For an
ineligible subject the chart area explains why instead (also in the button's
tooltip on Windows).
Choose exactly one additional grade, **1–5**, and type its weight as any positive
whole number supported by mark storage (**1–2147483647**), or adjust it with **− / +**
(invalid text restarts from the initial weight). Initially, the weight
is the most frequent positive weight in that subject; ties use the smaller weight.
Changing either selection replaces the hypothetical mark rather than adding more.

The results compare current and simulated weighted averages and their semester-end
estimates using the existing half-down bands. Both averages are calculated from
recorded marks, not extrapolated from the school average, which may differ.
Configured minus-grade estimation is respected and disclosed. The teacher still
decides the final grade.

Only subjects whose counted marks have supported numeric grades and known positive
weights offer simulation. Empty, points/percentage and other-scale subjects do not.
Zero-weight assessments contribute nothing. Letter-only text marks such as **X** or
**N** are left out only when excluding them reproduces the school's supplied average
(within its displayed precision); the controls then says how many were not counted.
Without a school average, or when it does not match, simulation stays unavailable.
Missing weights are never silently skipped.
Invalid weight input shows an explanation and clears the simulated result.
**Clear experiment** resets the grade and initial weight. Switching chart mode, choosing
another subject, a changed mark snapshot or leaving Marks discards the experiment. Nothing is saved, synced, added to the assessment list, or marked
read by experimenting.

## Simulate joker (#193)

A joker (Czech *žolík*) lets a pupil have one mark erased. The **Simulate** button
cycles **off → new → erase → off**: once simulating, a second line **new / erase**
under its label shows the active mode (the inactive word is pale), and pressing the
button again switches from adding a mark (**new**) to **Simulate joker** (**erase**);
a third press leaves simulation.

Simulate joker shows the same bar chart as Simulate new, but without the extra gray
bar and without mark or weight controls. Clicking (tapping) any counted bar grays it
(hatched) and removes that mark with its weight from the calculation; clicking it
again restores it, and clicking another bar moves the joker there, so at most one
mark is erased. Zero-weight assessments and skipped text marks cannot be erased.
Below the chart, a **With your joker** card compares the current → remaining average
and semester-end estimate, names the erased mark (grade, weight, date), and explains
when no counted marks would remain. The same eligibility, minus-grade estimation and
skipped-mark disclosures as Simulate new apply. **Clear experiment** restores the
erased mark; switching mode, subject or page discards the experiment and nothing is
saved. Whether a joker can actually be used is up to the school.

Bar selection uses the mouse or touch; there is no keyboard path for choosing the
bar on Windows yet.

## Grade estimation (#107)

**Settings > Grade estimation** enables **Estimate minus grades** by default.
The **Minus-grade offset** starts at **0.50**: `1-` counts as `1.50`.
Type an offset or use **− / +** to adjust it by **0.01**, within **0.01–0.99**.
The field's tooltip/help explains the range and conversion. Only `1-` through `4-` are supported;
`5-`, plus grades, points and arbitrary text are not assigned a numeric value.
The top-level estimation switch is the master: disabling it restores the
unsupported/text-only treatment for every child's minus grades and disables
all subordinate settings, without discarding saved mode, offsets or child switches.

**Configure per child** is off by default. Off uses shared settings for all
children on this device; on shows one compact row per child with its name,
estimation switch and **− / offset / +** editor. Child settings initially copy the shared settings and
remain saved when per-child mode is off. They are keyed by account and school,
not the child's editable name. Newly configured children copy the current shared settings.
Settings persist locally on Windows and Android; they do not sync between devices.

Current calculated weighted averages, child-wide summary averages, grade-band
colours and cumulative history all use the same effective child settings.
Original grades and school averages are never overwritten. Estimated timeline
labels carry `*`, with a notice in the subject summary and numeric explanation
in assessment details. History information identifies configured estimates;
modified provisional grades also use the offset for the target line, with an
asterisk in its explanation;
the existing partial-data and school-average consistency rules still apply.

## Limits

The documented marks endpoint has no historical school-year or semester
selector. A snapshot represents the period exposed by the school server, not
complete assessment history. Report cards, prediction, server confirmation and
Komens evaluation classification are outside this implementation.

## Implementation tasks

- [x] Typed API and capability responses with malformed-data checks.
- [x] Encrypted snapshots and local version acknowledgements.
- [x] Windows Subjects/All marks views and details.
- [x] Android Subjects/All marks views and details.
- [x] Focused checks and documentation.
- [ ] Maintainer verification on both platforms and a real school response.

## Using marks

### Windows overview navigation

Click a child's summary or **Show overview** above the subject list to return
to that child's overall page. The entry remains available when no numeric
gauge can be calculated. In **All children**, it shows only that child's
subjects without changing the account scope or the left-hand list.
Each compact summary places **Show overview** beside the child's name, keeping
more room for the list below. Empty status text does not reserve a header row.

Clicking the **Marks** heading above the subject list or selecting **Marks**
in the sidebar, including while Marks is already active,
returns to the overview for the current account scope. Both routes retain
search, list position and chart preference, and do not acknowledge unopened
assessments. These are navigation controls, not new child-wide charts.

Choose **Marks** in Windows navigation or the Android drawer. **Subjects**
shows the school's averages; **All marks** lists every individual assessment in the
loaded current-period snapshot (not historical semesters),
newest first. Choose one child or **All children** using the existing account
controls (or the child button on Android's marks screen). Search matches
subjects, children, captions, topics and grade/points text.

**All marks** has Messages-style sorting by **Date**, **Subject** or
**Assessment title**, and grouping by **None**, **Date**, **Child** (only in
multi-child scope) or **Subject**. Date order is newest first; subjects and
titles are alphabetical, with newest dates breaking ties. Groups remain
contiguous and their headers show counts and expand/collapse without opening
or acknowledging assessments. Windows shows dropdowns; Android's sliders
button opens the same chip-style options used by Messages.
Marks choices persist on each device independently of Messages; defaults are
Date sorting and no grouping. A saved Child grouping is temporarily inactive
in single-child scope and restored in multi-child scope.
Both Marks tabs use the same search size and magnifier styling as Messages.

Both lists use message-style two-line rows, alternating backgrounds and local
new-state dots. Child avatars appear only when showing multiple children.
The existing **Compact / Relaxed** list-density and reading-size settings apply
to marks immediately, just as they do to messages. Full assessment metadata
and individual subject grades remain in details rather than adding list rows.

Opening a subject does not acknowledge its assessments. Explicitly open an
assessment to clear its local **New or changed** indicator and inspect its
dates, weight or points status, teacher ID, topic and assessment type.
Subject notes, provisional grades and the snapshot time appear in details.

On Windows and Android, the subject header, summary and Bars/Graph controls
and charts stay above the assessment scrollbar. Only the assessments, their
details and subject notes scroll below them; hiding a chart gives the list
more space.
On short Android screens, the upper section can scroll independently so the
assessment list remains usable. Scrolling assessments never moves the charts.

**Refresh** downloads messages and marks together on Windows and Android,
regardless of the current view (#152). On Windows it is in the application title
bar, not the subject list. Initial sign-in also downloads marks, before message
attachments, so marks are available when continuing to read during attachment
downloads. Windows automatic refresh and Android scheduled checks use the same
combined flow; scheduled notifications remain about messages.

Each account signs in once per refresh. The existing child scope and **Always
refresh all children** preference apply to both data sets. While viewing Marks,
an account without a remembered password prompts for one for this refresh only;
it is not saved. Message-view refresh retains its sign-in flow for missing
passwords, and automatic/scheduled refreshes never prompt.

A failure downloading either data set does not prevent attempting the other.
Errors (including unavailable marks permissions) are reported rather than
replaced with empty snapshots. Successful downloads and previous snapshots
remain available, and other children can still refresh successfully. An account
counts as fully refreshed only when both data sets and attachments succeed.

Existing snapshots remain available offline. The message school-year selector
does not select a historical marks period: marks always show the latest
successfully saved period exposed by the school.

## Shared implementation

`KomensClient.FetchMarksAsync` first checks the account's `ShowMarks` right,
then retrieves and validates the marks response. `RefreshMarksAsync` saves
only a successful, validated download. Missing or denied capabilities are
reported as errors; no empty snapshot is substituted.

`LocalStore.LoadMarks` reads the latest account-scoped snapshot.
`SaveMarks` stores both marks and acknowledgement versions in an encrypted
SQLite payload, atomically retaining any previous acknowledgements for
assessments still present. The initial download is a baseline, even if empty.
Subsequent arrivals and edits are new until their current version is opened.
Changes to server unread/confirmation flags alone do not count as edits.

`AcknowledgeMark` requires the exact version the user opened. If a concurrent
refresh changed or removed it, acknowledgement fails visibly rather than
marking unseen changes as opened. None of these operations writes to Bakaláři.

The optional semester information is the server's reported current semester,
not a user-selectable historical period. Unknown API fields are retained in
the local payload, but only known assessment content participates in local
change detection. Private payloads are not used in regression fixtures.
