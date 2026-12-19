# Offline messages and attachments

[Back to README](../../README.md#features)

OBK stores downloaded messages and attachments locally, so searching and
reading continue without a school connection. Windows opens downloaded files;
Android can also share them with another installed app.

After sign-in, messages download before attachments. Once attachment downloads
start, you can explicitly choose to read messages while files continue downloading.
The bottom strip shows completed/total unique attachments and download details;
Android keeps it visible on both the message list and an open message.
Pending files cannot be opened or shared until their download is successfully
cached. A failed file download keeps the messages and already downloaded files;
retry sign-in or **Refresh** to download the missing files.

Background here means reading while OBK remains open, not downloads after closing
the app or guaranteed work while Android suspends it.

While reading during an attachment download, you can add another child.
Sign-in checks the new credentials immediately, then returns you to the current
reader. Messages and attachments download one child at a time, in the order
children were added. The status names the child downloading and whose download
starts next. Keep OBK open until all downloads finish. A failed download is
identified by child and does not prevent the next child's download.

Opening or exporting an attachment creates an unencrypted file outside the app.
Use files only when you trust their source and delete unnecessary copies.

| Windows dark | Android dark |
|:--:|:--:|
| ![Windows dark reader settings](../images/windows-dark-settings.png) | ![Android dark settings](../images/android-dark-settings.png) |

Both apps remain read-only: an offline action cannot reply, send an excuse, or
confirm a school message.

## Absences

Open **Absences** in the Windows sidebar or Android drawer, separately from
the **Excuses** message folder. The header shows the child's name; the content
summarizes days with records and the number of reported subjects.
Android uses **Date / Subjects** tabs; Windows has **Group by subject** on
the right inside the data box. The date view also offers **Group by month**.
Month grouping is on by default and shows collapsible months; open a month to see its days, or clear
the option to list individual dates. Dates include the short weekday, such
as "Tue 9/8/2026".

On Android, the subject overview shows overall absences, lessons and rate
above compact rows. Each row keeps the full name, absence/lesson count and rate
together without horizontal scrolling. Tap a row to expand its nonzero badges
inline (for example **1 late**); **All counters** includes explicit zeros.
Tap again to collapse. Dates and months use the same expandable layout, with
days below an expanded month. The sliders icon below the rows opens **Sort**:
descending and ascending orders for nonzero columns, plus **School order** to
reset. Sorting does not normally occupy an extra row.

On Windows, the child/scope name is inside the container before the view
title. **Group by subject** shows a summary table (lessons, absences and absence
rate) next to the always-visible counter details. Zero values appear as a
muted dash and a zero rate as a muted 0.0 %. Click a nonzero column header
to sort descending, again for ascending and a third time to reset.

On both platforms, the absences total adds
the five reported counters (base, late arrivals, early departures, school
activities and remote learning), and the rate divides it by lessons. Rates
above 12.5 % are orange and above 25 % red. The emphasized **All subjects**
row on Windows totals every column; Android places this overview above the
subject rows. By date, days sort
within their month. The school may
calculate its official rate differently; the info icon explains this.

The regular account **Refresh** updates absences alongside messages and
marks, including during initial download and already-enabled automatic
refreshes. **All children** keeps each child's data and status separate.
Missing permission for subject data does not hide daily records. A failed
refresh shows an error and keeps the previous records when available; it
does not turn missing data into zero absences.

## School events

Open **Events** in the Windows sidebar or Android drawer, below **Absences**.
The agenda starts with today's and upcoming dates of the events the school
assigns to the selected child or their class. Turn on **Show all school events**
to add the school's other published events, such as those for other classes,
and **Show past events** to add this school year's earlier dates, newest first.
The two filters share one row. The agenda marks event types with an icon and
shows organizing teachers by their school abbreviation, or their initials when
no abbreviation is published. Search matches titles, descriptions, classes,
teachers, rooms, children and dates.

An event with several dates appears once per date, labeled for example
**Date 2 of 3**. Select it on Windows, or tap it on Android, to see every date
and the description, classes, full teacher names, rooms, note and last change.
The event type is shown as an icon rather than repeated as a text field. When
the school uses the generic title **Akce třídy**, OBK uses the first non-empty
description line as the title and removes that line from the details; when
there is no description, it shows the untitled-event label. OBK shows only what
the school published and omits empty details. It does not show lists of
participating pupils.

In **All children**, an event listed for siblings at the same school appears
once. A child's chip is filled when the event concerns that child and outlined
when the event only appears on that child's school list.

The regular account **Refresh** downloads events alongside messages, marks and
absences, and they remain readable offline. Windows shows the last download
under the Events title; Android shows it in the footer. A failed refresh keeps
the previous events and names the problem for each child. Schools or accounts
without events are reported as unavailable, which differs from an empty list.
OBK cannot register for, confirm or change school events.
