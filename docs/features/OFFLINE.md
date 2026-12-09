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
the **Excuses** message folder. Each child has a header summarizing days
with records and the number of reported subjects, where available. The list
shows a table of dated records by default; check **Group by subject** to see
a table of the counters the school made available for each subject. Use the
info icon to learn why OBK uses the school's API field names. OBK does not calculate percentages,
combine counters, assume a reporting period, or let you edit records.

The regular account **Refresh** updates absences alongside messages and
marks, including during initial download and already-enabled automatic
refreshes. **All children** keeps each child's data and status separate.
Missing permission for subject data does not hide daily records. A failed
refresh shows an error and keeps the previous records when available; it
does not turn missing data into zero absences.
