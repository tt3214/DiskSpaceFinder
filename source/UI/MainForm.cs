using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using DiskSpaceFinder.Core;
using WUH.Shared;

namespace DiskSpaceFinder.UI
{
    public sealed class MainForm : UtilityForm
    {
        private readonly StatusPanel _status;
        private readonly ComboBox _target;
        private readonly Button _choose;
        private readonly Button _scan;
        private readonly Button _cancel;
        private readonly Label _driveText;
        private readonly Panel _driveBar;
        private readonly Button _up;
        private readonly Button _foldersView;
        private readonly Button _filesView;
        private readonly Button _openExplorer;
        private readonly Label _where;
        private readonly ThemedListView _list;
        private readonly ColumnHeader _lastColumn;
        private readonly Label _note;
        private readonly System.Windows.Forms.Timer _timer = new System.Windows.Forms.Timer { Interval = 200 };
        private readonly bool _sample;

        private CancellationTokenSource _cts;
        private ScanProgress _progress;
        private ScanResult _result;
        private FolderNode _current;
        private bool _biggestFiles;
        private DriveSpace _drive;
        private Stopwatch _clock;

        public MainForm(string[] args) : base("Disk Space Finder", "See what is filling up your drive. It only looks: it never deletes or changes anything.", 800)
        {
            _sample = Environment.GetEnvironmentVariable("WUH_SAMPLE") == "1";

            Root.Controls.Add(FieldLabel("Drive or folder to scan"));
            var pick = new FlowLayoutPanel { FlowDirection = FlowDirection.LeftToRight, AutoSize = true, WrapContents = false, Margin = new Padding(0, S(2), 0, S(8)) };
            _target = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                Width = S(330),
                FlatStyle = Theme.IsDark ? FlatStyle.Flat : FlatStyle.System,
                BackColor = Theme.InputBackground,
                ForeColor = Theme.Text,
                Margin = new Padding(0, S(4), S(8), 0),
            };
            foreach (var d in DriveSpace.ScannableDrives()) _target.Items.Add(d);
            if (_target.Items.Count == 0) _target.Items.Add(@"C:\");
            var systemDrive = Path.GetPathRoot(Environment.GetFolderPath(Environment.SpecialFolder.Windows)) ?? @"C:\";
            var index = _target.Items.IndexOf(systemDrive);
            _target.SelectedIndex = index >= 0 ? index : 0;
            _target.SelectedIndexChanged += (s, e) => ShowDrive();
            _choose = SecondaryButton("Choose folder…", 130);
            _choose.Margin = new Padding(0, 0, S(8), 0);
            _choose.Click += (s, e) => ChooseFolder();
            _scan = PrimaryButton("Scan", 90);
            _scan.Margin = new Padding(0, 0, S(8), 0);
            _scan.Click += (s, e) => StartScan();
            _cancel = SecondaryButton("Cancel", 90);
            _cancel.Margin = Padding.Empty;
            _cancel.Visible = false;
            _cancel.Click += (s, e) => _cts?.Cancel();
            pick.Controls.AddRange(new Control[] { _target, _choose, _scan, _cancel });
            Root.Controls.Add(pick);

            _driveText = new Label { AutoSize = true, ForeColor = Theme.MutedText, Margin = new Padding(0, 0, 0, S(4)), UseMnemonic = false };
            Root.Controls.Add(_driveText);
            _driveBar = new Panel { Width = ContentWidth, Height = S(8), Margin = new Padding(0, 0, 0, S(4)) };
            _driveBar.Paint += PaintDriveBar;
            Root.Controls.Add(_driveBar);

            _status = NewStatusPanel();
            _status.Margin = new Padding(0, S(6), 0, S(10));
            Root.Controls.Add(_status);

            var nav = new FlowLayoutPanel { FlowDirection = FlowDirection.LeftToRight, AutoSize = true, WrapContents = false, Margin = new Padding(0, 0, 0, S(6)) };
            _up = SecondaryButton("↑ Up", 70);
            _up.Margin = new Padding(0, 0, S(16), 0);
            _up.Click += (s, e) => GoUp();
            _foldersView = SecondaryButton("Folders", 90);
            _foldersView.Margin = new Padding(0, 0, S(4), 0);
            _foldersView.Click += (s, e) => SetView(false);
            _filesView = SecondaryButton("Biggest files", 110);
            _filesView.Margin = new Padding(0, 0, S(16), 0);
            _filesView.Click += (s, e) => SetView(true);
            _openExplorer = SecondaryButton("Open in Explorer", 150);
            _openExplorer.Margin = Padding.Empty;
            _openExplorer.Click += (s, e) => OpenInExplorer();
            nav.Controls.AddRange(new Control[] { _up, _foldersView, _filesView, _openExplorer });
            Root.Controls.Add(nav);

            _where = new Label
            {
                Text = "",
                AutoSize = false,
                AutoEllipsis = true,
                Width = ContentWidth,
                Height = S(22),
                Font = new Font("Segoe UI Semibold", 9.75f),
                Margin = new Padding(0, 0, 0, S(4)),
                UseMnemonic = false,
            };
            Root.Controls.Add(_where);

            _list = new ThemedListView(Theme) { Width = ContentWidth, Height = S(300), Margin = Padding.Empty };
            _list.Columns.Add("Name", S(300));
            _list.Columns.Add("Type", S(70));
            _list.Columns.Add("Size", S(90));
            _list.Columns.Add("Share", S(60));
            _list.Columns.Add("Bar", S(120));
            _lastColumn = _list.Columns.Add("Files inside", S(120));
            _list.DoubleClick += (s, e) => Activate_();
            _list.KeyDown += ListKeyDown;
            _list.SelectedIndexChanged += (s, e) => UpdateButtons();
            Root.Controls.Add(_list);

            _note = new Label
            {
                AutoSize = true,
                MaximumSize = new Size(ContentWidth, 0),
                ForeColor = Theme.MutedText,
                Margin = new Padding(0, S(8), 0, 0),
                UseMnemonic = false,
            };
            Root.Controls.Add(_note);

            var close = PrimaryButton("Close", 96);
            close.Margin = new Padding(0, S(12), 0, 0);
            close.Click += (s, e) => Close();
            Root.Controls.Add(ButtonRow(close));
            Root.Controls.Add(FooterLabel("Version " + Version + "  ·  Everything happens on this PC. Nothing is uploaded, deleted or changed. Sizes are the sizes of the files, not the space they take on disk."));
            CancelButton = close;

            Shown += (s, e) => ActiveControl = _scan;
            _timer.Tick += (s, e) => ShowScanProgress();
            Disposed += (s, e) => _timer.Dispose();

            ShowDrive();
            if (_sample)
            {
                _drive = SampleData.Drive();
                UpdateDriveLabels(@"C:\");
                ShowResult(SampleData.Build(), TimeSpan.FromSeconds(41));
            }
            else
            {
                _status.Show(StatusKind.Info, "Choose a drive or folder, then select Scan.",
                    "A full drive can take a few minutes. You can cancel at any time.");
                SetNote("");
                UpdateButtons();
            }
            SetViewButtons();

            // Shortcut: DiskSpaceFinder.exe --scan="D:\Photos" starts straight away.
            var startPath = args?.Select(a => a.StartsWith("--scan=") ? a.Substring(7).Trim('"') : null).FirstOrDefault(a => !string.IsNullOrEmpty(a));
            if (startPath != null && !_sample && Directory.Exists(startPath))
            {
                var i = _target.Items.IndexOf(startPath);
                if (i < 0) i = _target.Items.Add(startPath);
                _target.SelectedIndex = i;
                Shown += (s, e) => StartScan();
            }
        }

        // ── choosing what to scan ──

        private string TargetPath => _target.SelectedItem as string;

        private void ChooseFolder()
        {
            using (var dialog = new FolderBrowserDialog { Description = "Choose the folder to scan", ShowNewFolderButton = false })
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                var path = dialog.SelectedPath;
                var i = _target.Items.IndexOf(path);
                if (i < 0) i = _target.Items.Add(path);
                _target.SelectedIndex = i;
            }
        }

        private void ShowDrive()
        {
            if (_sample) return;
            var path = TargetPath;
            _drive = path == null ? null : DriveSpace.For(path);
            UpdateDriveLabels(path);
        }

        private void UpdateDriveLabels(string path)
        {
            if (_drive == null)
                _driveText.Text = "Drive size is not available for this location.";
            else
            {
                var root = Path.GetPathRoot(path ?? @"C:\") ?? "";
                _driveText.Text = "Drive " + root.TrimEnd('\\') + "   " + SizeFormat.Format(_drive.Used) + " used of " + SizeFormat.Format(_drive.Total) +
                                  "   ·   " + SizeFormat.Format(_drive.Free) + " free";
            }
            _driveBar.Invalidate();
        }

        private void PaintDriveBar(object sender, PaintEventArgs e)
        {
            using (var back = new SolidBrush(Theme.Border))
                e.Graphics.FillRectangle(back, 0, 0, _driveBar.Width, _driveBar.Height);
            if (_drive == null) return;
            var w = (int)(_driveBar.Width * _drive.UsedPercent / 100.0);
            var high = _drive.UsedPercent >= 90;
            using (var fill = new SolidBrush(high ? Theme.Error : Theme.Primary))
                e.Graphics.FillRectangle(fill, 0, 0, w, _driveBar.Height);
        }

        // ── scanning ──

        private void StartScan()
        {
            var path = TargetPath;
            if (path == null || _cts != null) return;
            if (!Directory.Exists(path))
            {
                _status.Show(StatusKind.Error, "That folder could not be found.", "Choose a drive or folder again.");
                return;
            }
            _cts = new CancellationTokenSource();
            _progress = new ScanProgress();
            _clock = Stopwatch.StartNew();
            _result = null;
            _current = null;
            _list.Items.Clear();
            _where.Text = "";
            SetNote("");
            SetScanning(true);
            ShowScanProgress();
            _timer.Start();
            var cts = _cts;
            var progress = _progress;
            Task.Run(() => DiskScanner.Scan(path, progress, cts.Token)).ContinueWith(t =>
            {
                if (IsDisposed || !IsHandleCreated) return;
                BeginInvoke((Action)(() => ScanFinished(t, cts)));
            });
        }

        private void ScanFinished(Task<ScanResult> t, CancellationTokenSource cts)
        {
            _timer.Stop();
            _clock.Stop();
            _cts = null;
            cts.Dispose();
            SetScanning(false);
            if (t.IsCanceled || (t.IsFaulted && t.Exception.InnerExceptions.OfType<OperationCanceledException>().Any()))
            {
                _status.Show(StatusKind.Info, "Scan cancelled.", "Nothing was changed. Select Scan to start again.");
                UpdateButtons();
                return;
            }
            if (t.IsFaulted)
            {
                _status.Show(StatusKind.Error, "The scan could not be completed.",
                    "The folder may have been removed or you may not have permission to read it.");
                UpdateButtons();
                return;
            }
            ShowDrive();
            ShowResult(t.Result, _clock.Elapsed);
        }

        private void SetScanning(bool scanning)
        {
            _scan.Enabled = !scanning;
            _choose.Enabled = !scanning;
            _target.Enabled = !scanning;
            _cancel.Visible = scanning;
            UpdateButtons();
        }

        private void ShowScanProgress()
        {
            if (_progress == null) return;
            _status.Show(StatusKind.Progress, "Scanning… " + SizeFormat.Items(_progress.Items) + " so far, " + SizeFormat.Format(_progress.Bytes) + " found.",
                "Now in: " + Shorten(_progress.CurrentFolder, 90));
        }

        private static string Shorten(string path, int max)
        {
            if (string.IsNullOrEmpty(path) || path.Length <= max) return path ?? "";
            return path.Substring(0, Math.Min(10, max / 4)) + "…" + path.Substring(path.Length - (max - Math.Min(10, max / 4) - 1));
        }

        private void ShowResult(ScanResult result, TimeSpan took)
        {
            _result = result;
            var secs = took.TotalSeconds < 10 ? took.TotalSeconds.ToString("0.0") : ((int)took.TotalSeconds).ToString();
            _status.Show(StatusKind.Success, "Scan finished: " + SizeFormat.Format(result.TotalBytes) + " in " + SizeFormat.Items(result.FileCount).Replace("item", "file") + ".",
                "Took " + secs + " seconds. Double-click a folder to look inside it.");
            var notes = "";
            if (result.UnreadableFolders > 0)
                notes = result.UnreadableFolders + (result.UnreadableFolders == 1 ? " folder" : " folders") +
                        " could not be read and " + (result.UnreadableFolders == 1 ? "is" : "are") + " not counted. Some system folders are skipped without administrator rights, so the total can be lower than what Windows reports as used.";
            else
                notes = "Every folder was read.";
            if (result.LinksSkipped > 0)
                notes += " " + result.LinksSkipped + (result.LinksSkipped == 1 ? " shortcut link" : " shortcut links") + " to other folders " + (result.LinksSkipped == 1 ? "was" : "were") + " not followed.";
            SetNote(notes);
            _biggestFiles = false;
            SetViewButtons();
            ShowFolder(result.Root);
        }

        private void SetNote(string text)
        {
            _note.Text = text;
            _note.Visible = text.Length > 0;
        }

        // ── showing results ──

        private void ShowFolder(FolderNode node)
        {
            _current = node;
            RenderList();
        }

        private void RenderList()
        {
            _list.BeginUpdate();
            _list.Items.Clear();
            if (_result != null)
            {
                if (_biggestFiles)
                {
                    _lastColumn.Text = "Folder";
                    _where.Text = "The biggest files found in " + _result.Root.Path;
                    foreach (var f in _result.BiggestFiles)
                    {
                        var pct = SizeFormat.Percent(f.Size, _result.TotalBytes);
                        var item = new ListViewItem(new[] { f.Name, "File", SizeFormat.Format(f.Size), SizeFormat.FormatPercent(pct), SizeFormat.Bar(pct, 10), f.FolderPath }) { Tag = f };
                        _list.Items.Add(item);
                    }
                }
                else if (_current != null)
                {
                    _lastColumn.Text = "Files inside";
                    _where.Text = _current.Path + "   ·   " + SizeFormat.Format(_current.Size);
                    foreach (var e in _current.GetEntries())
                    {
                        var type = e.Kind == EntryKind.Folder ? "Folder" : e.Kind == EntryKind.File ? "File" : "Files";
                        var name = e.Name + (e.Unreadable ? "  (could not read)" : "");
                        var inside = e.Kind == EntryKind.File ? "" : e.ItemCount.ToString("N0");
                        _list.Items.Add(new ListViewItem(new[] { name, type, SizeFormat.Format(e.Size), SizeFormat.FormatPercent(e.Percent), SizeFormat.Bar(e.Percent, 10), inside }) { Tag = e });
                    }
                    if (_list.Items.Count == 0)
                        _where.Text += "   (empty)";
                }
            }
            _list.EndUpdate();
            _list.FillLastColumn();
            if (_list.Items.Count > 0) _list.Items[0].Selected = true;
            UpdateButtons();
        }

        private void SetView(bool biggest)
        {
            if (_result == null || _biggestFiles == biggest) return;
            _biggestFiles = biggest;
            SetViewButtons();
            RenderList();
        }

        private void SetViewButtons()
        {
            var has = _result != null && _cts == null;
            Mark(_foldersView, has && !_biggestFiles);
            Mark(_filesView, has && _biggestFiles);
        }

        private void Mark(Button b, bool on)
        {
            b.BackColor = on ? Theme.Primary : Theme.Surface;
            b.ForeColor = on ? Theme.OnPrimary : Theme.Text;
            b.FlatAppearance.BorderColor = on ? Theme.Primary : Theme.Border;
        }

        private void UpdateButtons()
        {
            var has = _result != null && _cts == null;
            _foldersView.Enabled = has;
            _filesView.Enabled = has;
            _up.Enabled = has && !_biggestFiles && _current != null && _current.Parent != null;
            _openExplorer.Enabled = has && (_list.SelectedItems.Count > 0 || _current != null);
            SetViewButtons();
        }

        private void Activate_()
        {
            if (_list.SelectedItems.Count == 0) return;
            var tag = _list.SelectedItems[0].Tag;
            if (tag is Entry e && e.Kind == EntryKind.Folder && e.Folder != null) ShowFolder(e.Folder);
            else OpenInExplorer();
        }

        private void GoUp()
        {
            if (_current?.Parent == null) return;
            var from = _current;
            ShowFolder(_current.Parent);
            foreach (ListViewItem item in _list.Items)
                if (item.Tag is Entry e && e.Folder == from)
                {
                    _list.SelectedItems.Clear();
                    item.Selected = true;
                    item.EnsureVisible();
                    break;
                }
        }

        private void ListKeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter) { Activate_(); e.Handled = true; e.SuppressKeyPress = true; }
            else if (e.KeyCode == Keys.Back) { GoUp(); e.Handled = true; e.SuppressKeyPress = true; }
        }

        private void OpenInExplorer()
        {
            if (_sample || _result == null) return;
            string args = null;
            var tag = _list.SelectedItems.Count > 0 ? _list.SelectedItems[0].Tag : null;
            if (tag is BigFile bf) args = "/select,\"" + bf.FullPath + "\"";
            else if (tag is Entry e)
                args = e.Kind == EntryKind.File ? "/select,\"" + e.FullPath + "\"" : "\"" + e.FullPath + "\"";
            else if (_current != null) args = "\"" + _current.Path + "\"";
            if (args == null) return;
            try
            {
                Process.Start(new ProcessStartInfo("explorer.exe", args) { UseShellExecute = true });
            }
            catch (Win32Exception)
            {
                _status.Show(StatusKind.Warning, "File Explorer could not be opened.");
            }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            _cts?.Cancel();
            base.OnFormClosing(e);
        }
    }
}
