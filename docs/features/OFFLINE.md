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
The controls sit inside the data box: **Group by subject** and, in the date
view, **Group by month**. Android stacks these controls so their labels remain
readable with larger text; Windows places them on the right. Month grouping is
on by default and shows collapsible months; open a month to see its days, or clear
the option to list individual dates. Dates include the short weekday, such
as "Tue 9/8/2026".

On Android, subjects appear as cards with the full name, absences, lessons
and rate together, without horizontal scrolling. Dates and months use cards
with their nonzero counter badges; **Show days** expands a month in place.
Tap any card (including **All subjects**) for a native bottom sheet with
counter details. **Show zero counters** exposes all counter types with
explicit numeric zeros. Close the sheet with **Close details**, Android Back,
or the native dismiss gesture. The **Sort** picker offers descending and
ascending orders for nonzero columns, plus **School order** to reset.

On Windows, the child/scope name is inside the container before the view
title. **Group by subject** shows a summary table (lessons, absences and absence
rate) next to the always-visible counter details. Zero values appear as a
muted dash and a zero rate as a muted 0.0 %. Click a nonzero column header
to sort descending, again for ascending and a third time to reset.

On both platforms, the absences total adds
the five reported counters (base, late arrivals, early departures, school
activities and remote learning), and the rate divides it by lessons. Rates
above 12.5 % are orange and above 25 % red. The emphasized **All subjects**
row totals every column. Totals stay last and, by date, days sort
within their month. The school may
calculate its official rate differently; the info icon explains this.

The regular account **Refresh** updates absences alongside messages and
marks, including during initial download and already-enabled automatic
refreshes. **All children** keeps each child's data and status separate.
Missing permission for subject data does not hide daily records. A failed
refresh shows an error and keeps the previous records when available; it
does not turn missing data into zero absences.
