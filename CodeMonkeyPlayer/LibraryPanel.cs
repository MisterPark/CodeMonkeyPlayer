using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace CodeMonkeyPlayer
{
    internal sealed class LibraryPanel : UserControl
    {
        public event Action<VideoMetadata> MetadataSaved;
        private void UpdateStats(VideoMetadata value)
        {
            stats.Text = "점수 " + value.Score.ToString("0.00") + "  ·  재생 " + value.PlayCount + "회\n최근 7일 " + value.WatchHistoryUtc.Count(t => t >= DateTime.UtcNow.AddDays(-7)) + "회";
        }
        public TabControl Tabs { get; } = new TabControl { Dock = DockStyle.Fill };
        public TabPage PlaylistPage { get; } = new TabPage("재생목록") { BackColor = Color.FromArgb(31, 34, 42) };
        public TabPage WorkPage { get; } = new TabPage("작업폴더") { BackColor = Color.FromArgb(25, 28, 36) };
        public TabPage MetadataPage { get; } = new TabPage("메타데이터") { BackColor = Color.FromArgb(25, 28, 36) };
        private readonly MetadataStore store;
        private readonly Action<string> play;
        private readonly ComboBox folders = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Top, DropDownWidth = 650 };
        private readonly CheckBox recursive = new CheckBox { Text = "하위 폴더 포함", AutoSize = true, Checked = true };
        private readonly ListView files = new ListView { Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true, MultiSelect = false, HideSelection = false };
        private readonly ImageList images = new ImageList { ImageSize = new Size(80, 45), ColorDepth = ColorDepth.Depth32Bit };
        private readonly ComboBox sortBy = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 115 };
        private readonly CheckBox descending = new CheckBox { Text = "내림차순", AutoSize = true, Checked = true };
        private readonly ComboBox performerFilter = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 200, DropDownWidth = 320 };
        private readonly Dictionary<string, VideoMetadata> entries = new Dictionary<string, VideoMetadata>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, int> thumbnailIndices = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> metadataErrors = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly string[] columns = { "파일명", "점수", "재생 수", "이름", "최근 시청", "얼굴점수", "몸매점수", "국가", "출연자", "전체 경로", "코멘트" };
        private bool updatingList, updatingFilters;
        private int inaccessibleFolders;
        private readonly TextBox title = new TextBox { Dock = DockStyle.Top };
        private readonly TextBox path = new TextBox { Dock = DockStyle.Top, ReadOnly = true, Multiline = true, Height = 65 };
        private readonly TextBox comment = new TextBox { Dock = DockStyle.Top, Multiline = true, Height = 80, ScrollBars = ScrollBars.Vertical };
        private readonly TextBox performers = new TextBox { Dock = DockStyle.Top, Multiline = true, Height = 60, ScrollBars = ScrollBars.Vertical };
        private readonly CheckBox faceRated = new CheckBox { Text = "얼굴점수", AutoSize = true };
        private readonly CheckBox bodyRated = new CheckBox { Text = "몸매점수", AutoSize = true };
        private readonly NumericUpDown faceScore = NewRating();
        private readonly NumericUpDown bodyScore = NewRating();
        private readonly ComboBox country = new ComboBox { Dock = DockStyle.Top, DropDownStyle = ComboBoxStyle.DropDown, AutoCompleteMode = AutoCompleteMode.SuggestAppend, AutoCompleteSource = AutoCompleteSource.ListItems };
        private static NumericUpDown NewRating() => new NumericUpDown { Minimum = 0, Maximum = 10, DecimalPlaces = 1, Increment = 0.1m, Width = 85, Enabled = false };
        private readonly TextBox history = new TextBox { Dock = DockStyle.Top, ReadOnly = true, Multiline = true, Height = 90, ScrollBars = ScrollBars.Vertical };
        private readonly Label stats = new Label { Dock = DockStyle.Top, AutoSize = true };
        private readonly Label message = new Label { Dock = DockStyle.Bottom, Height = 42 };
        private readonly PictureBox preview = new PictureBox { Dock = DockStyle.Top, Height = 120, SizeMode = PictureBoxSizeMode.Zoom };
        private readonly Button save = new Button { Text = "메타데이터 저장", AutoSize = true };
        private string selectedPath;
        private bool dirty, loading;
        private int scan;

        public LibraryPanel(MetadataStore store, Action<string> play)
        {
            this.store = store; this.play = play;
            Dock = DockStyle.Fill;
            Size = new Size(400, 650);
            BackColor = Color.FromArgb(25, 28, 36); ForeColor = Color.WhiteSmoke;
            Font = new Font("맑은 고딕", 9F);
            var toolbar = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(8) };

            AddButton(toolbar, "폴더 추가", AddFolder);
            AddButton(toolbar, "폴더 제거", () =>
            {
                if (folders.SelectedItem == null) return;
                var remaining = folders.Items.Cast<string>().Where(x => x != (string)folders.SelectedItem).ToArray();
                try { store.SaveFolders(remaining); folders.Items.Remove(folders.SelectedItem); if (folders.Items.Count > 0) folders.SelectedIndex = 0; else RefreshFiles(); }
                catch (Exception ex) { Error(ex); }
            });
            AddButton(toolbar, "새로고침", RefreshFiles);
            toolbar.Controls.Add(recursive);
            files.SmallImageList = images; files.BackColor = BackColor; files.ForeColor = ForeColor;
            for (int i = 0; i < columns.Length; i++) files.Columns.Add(columns[i], i == 0 ? 185 : i == 1 || i == 2 ? 70 : 140);
            sortBy.Items.AddRange(columns); sortBy.SelectedIndex = (int)LibrarySort.Score;
            var sorting = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(4) };
            sorting.Controls.Add(new Label { Text = "정렬", AutoSize = true, Padding = new Padding(0, 5, 0, 0) });
            sorting.Controls.Add(sortBy); sorting.Controls.Add(descending);
            var filtering = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(4) };
            filtering.Controls.Add(new Label { Text = "출연자", AutoSize = true, Padding = new Padding(0, 5, 0, 0) });
            filtering.Controls.Add(performerFilter);
            WorkPage.Controls.Add(files); WorkPage.Controls.Add(filtering); WorkPage.Controls.Add(sorting); WorkPage.Controls.Add(toolbar); WorkPage.Controls.Add(folders);
            UpdatePerformerFilter();
            sortBy.SelectedIndexChanged += (s, e) => RenderFiles();
            descending.CheckedChanged += (s, e) => RenderFiles();
            performerFilter.SelectedIndexChanged += (s, e) => { if (!updatingFilters) RenderFiles(); };
            files.ColumnClick += (s, e) =>
            {
                if (sortBy.SelectedIndex == e.Column) descending.Checked = !descending.Checked;
                else sortBy.SelectedIndex = e.Column;
            };
            var details = new TableLayoutPanel { Dock = DockStyle.Fill, AutoScroll = true, ColumnCount = 1, Padding = new Padding(12) };
            details.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            Action<Control> row = c => { int n = details.RowCount++; details.RowStyles.Add(new RowStyle(SizeType.AutoSize)); c.Margin = new Padding(0, 4, 0, 8); details.Controls.Add(c, 0, n); };
            row(preview);
            var thumbnailButtons = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Top };
            AddButton(thumbnailButtons, "썸네일 변경", ChangeThumbnail);
            AddButton(thumbnailButtons, "자동 썸네일", () => UpdateThumbnail(null));
            row(thumbnailButtons);
            row(new Label { Text = "이름 (영상 파일명은 변경하지 않음)", AutoSize = true }); row(title);
            row(new Label { Text = "전체 경로", AutoSize = true }); row(path);
            row(stats);
            row(new Label { Text = "사용자 평가 (0~10점 · 체크 해제 시 미입력)", AutoSize = true });
            var ratings = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true };
            ratings.Controls.AddRange(new Control[] { faceRated, faceScore, bodyRated, bodyScore });
            row(ratings);
            row(new Label { Text = "국가 (선택 또는 직접 입력)", AutoSize = true }); row(country);
            country.Items.Add("알 수 없음");
            var countries = new SortedSet<string>(StringComparer.CurrentCulture);
            foreach (var culture in System.Globalization.CultureInfo.GetCultures(System.Globalization.CultureTypes.SpecificCultures))
            {
                try { countries.Add(new System.Globalization.RegionInfo(culture.Name).DisplayName); }
                catch (ArgumentException) { }
            }
            country.Items.AddRange(countries.Cast<object>().ToArray());
            country.SelectedIndex = 0;
            row(new Label { Text = "출연자 (여러 명: 줄바꿈 또는 쉼표로 구분)", AutoSize = true }); row(performers);
            row(new Label { Text = "시청 기록 (현지 시간)", AutoSize = true }); row(history);
            row(new Label { Text = "코멘트", AutoSize = true }); row(comment);
            row(new Label { Text = "점수 = 10×log₂(1+재생 수) + 5×최근 7일 재생 수\n+ 30×exp(−마지막 시청 후 일수/7)\n+ 얼굴점수×2 + 몸매점수×2\n미시청 시 시청 점수 0 · 미입력 평가는 0\n저장 위치: " + store.Root, AutoSize = true, MaximumSize = new Size(350, 0) });
            MetadataPage.Controls.Add(details);
            var editorActions = new Panel { Dock = DockStyle.Bottom, Height = 42, Padding = new Padding(4) };
            save.Dock = DockStyle.Right; save.FlatStyle = FlatStyle.Flat;
            editorActions.Controls.Add(save);
            MetadataPage.Controls.Add(editorActions);
            Tabs.TabPages.AddRange(new[] { PlaylistPage, WorkPage, MetadataPage });
            Controls.Add(Tabs); Controls.Add(message);
            Tabs.Selecting += (s, e) => { if (!SaveEdits()) e.Cancel = true; };
            foreach (var box in new[] { title, path, comment, history, performers }) { box.BackColor = Color.FromArgb(40, 45, 56); box.ForeColor = ForeColor; }
            title.TextChanged += (s, e) => { if (!loading) dirty = true; };
            comment.TextChanged += (s, e) => { if (!loading) dirty = true; };
            performers.TextChanged += (s, e) => { if (!loading) dirty = true; };
            faceRated.CheckedChanged += (s, e) => { faceScore.Enabled = faceRated.Checked; if (!loading) dirty = true; };
            bodyRated.CheckedChanged += (s, e) => { bodyScore.Enabled = bodyRated.Checked; if (!loading) dirty = true; };
            faceScore.ValueChanged += (s, e) => { if (!loading) dirty = true; };
            bodyScore.ValueChanged += (s, e) => { if (!loading) dirty = true; };
            country.TextChanged += (s, e) => { if (!loading) dirty = true; };
            foreach (Control input in new Control[] { faceScore, bodyScore, country }) { input.BackColor = title.BackColor; input.ForeColor = ForeColor; }
            save.Click += (s, e) => SaveEdits();
            folders.SelectedIndexChanged += (s, e) => RefreshFiles(); recursive.CheckedChanged += (s, e) => RefreshFiles();
            files.SelectedIndexChanged += (s, e) => { if (!updatingList && files.SelectedItems.Count > 0) ShowVideo((string)files.SelectedItems[0].Tag); };
            files.DoubleClick += (s, e) => { if (files.SelectedItems.Count > 0 && SaveEdits()) play((string)files.SelectedItems[0].Tag); };
            files.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter && files.SelectedItems.Count > 0 && SaveEdits()) { play((string)files.SelectedItems[0].Tag); e.Handled = true; } };

            Disposed += (s, e) => { scan++; preview.Image?.Dispose(); images.Dispose(); };
            try { foreach (var folder in store.ReadFolders()) folders.Items.Add(folder); if (folders.Items.Count > 0) folders.SelectedIndex = 0; }
            catch (Exception ex) { Error(ex); }
        }
        private static void AddButton(Control parent, string text, Action action)
        {
            var button = new Button { Text = text, AutoSize = true, FlatStyle = FlatStyle.Flat, Margin = new Padding(4) };
            button.Click += (s, e) => action(); parent.Controls.Add(button);
        }
        private void Error(Exception ex) { message.Text = "저장/읽기 실패: " + ex.Message; }
        private void AddFolder()
        {
            using (var dialog = new FolderBrowserDialog()) if (dialog.ShowDialog(this) == DialogResult.OK)
            {
                string folder = dialog.SelectedPath;
                if (folders.Items.Cast<string>().Any(x => string.Equals(x, folder, StringComparison.OrdinalIgnoreCase))) { folders.SelectedItem = folder; return; }
                try { store.SaveFolders(folders.Items.Cast<string>().Concat(new[] { folder })); folders.Items.Add(folder); folders.SelectedItem = folder; }
                catch (Exception ex) { Error(ex); }
            }
        }
        private static List<string> Enumerate(string root, bool recurse, List<string> warnings)
        {
            var result = new List<string>(); var pending = new Stack<string>(); pending.Push(root);
            while (pending.Count > 0)
            {
                string folder = pending.Pop();
                try
                {
                    result.AddRange(Directory.EnumerateFiles(folder).Where(MetadataStore.IsVideo));
                    if (recurse) foreach (var sub in Directory.EnumerateDirectories(folder))
                        if ((File.GetAttributes(sub) & FileAttributes.ReparsePoint) == 0) pending.Push(sub);
                }
                catch (IOException) { warnings.Add(folder); }
                catch (UnauthorizedAccessException) { warnings.Add(folder); }
            }
            return result.OrderBy(x => x, StringComparer.CurrentCultureIgnoreCase).ToList();
        }
        private void UpdatePerformerFilter()
        {
            string selected = performerFilter.SelectedIndex >= 2 ? (string)performerFilter.SelectedItem : null;
            bool unassigned = performerFilter.SelectedIndex == 1;
            updatingFilters = true;
            performerFilter.Items.Clear(); performerFilter.Items.Add("전체 출연자"); performerFilter.Items.Add("출연자 미입력");
            performerFilter.Items.AddRange(entries.Values.SelectMany(x => x.Performers).Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(x => x, StringComparer.CurrentCultureIgnoreCase).Cast<object>().ToArray());
            int index = selected == null ? -1 : performerFilter.Items.IndexOf(selected);
            if (selected != null && index < 2) index = performerFilter.Items.Add(selected);
            performerFilter.SelectedIndex = index >= 2 ? index : unassigned ? 1 : 0;
            updatingFilters = false;
        }
        private void RenderFiles()
        {
            if (IsDisposed) return;
            string selection = files.SelectedItems.Count > 0 ? (string)files.SelectedItems[0].Tag : null;
            DateTime now = DateTime.UtcNow;
            var rows = LibraryQuery.Select(entries.Values, (LibrarySort)Math.Max(0, sortBy.SelectedIndex), descending.Checked, now,
                performerFilter.SelectedIndex >= 2 ? (string)performerFilter.SelectedItem : null, performerFilter.SelectedIndex == 1);
            updatingList = true; files.BeginUpdate();
            try
            {
                files.Items.Clear();
                foreach (var value in rows)
                {
                    int thumbnail; if (!thumbnailIndices.TryGetValue(value.FilePath, out thumbnail)) thumbnail = 0;
                    var item = new ListViewItem(Path.GetFileName(value.FilePath), thumbnail) { Tag = value.FilePath };
                    item.SubItems.AddRange(new[] { value.ScoreAt(now).ToString("0.00"), value.PlayCount.ToString(), value.Name ?? "",
                        value.PlayCount == 0 ? "미시청" : value.WatchHistoryUtc.Max().ToLocalTime().ToString("yyyy-MM-dd HH:mm"),
                        value.FaceScore?.ToString("0.0") ?? "미입력", value.BodyScore?.ToString("0.0") ?? "미입력", value.Country,
                        string.Join(", ", value.Performers), value.FilePath, value.Comment ?? "" });
                    item.ToolTipText = value.FilePath + "\n점수 " + value.ScoreAt(now).ToString("0.00") + " · 재생 " + value.PlayCount
                        + "회\n출연자: " + (value.Performers.Count == 0 ? "미입력" : string.Join(", ", value.Performers))
                        + (metadataErrors.Contains(value.FilePath) ? "\n메타데이터를 읽지 못했습니다. 파일을 확인하세요." : "");
                    files.Items.Add(item); item.Selected = string.Equals(selection, value.FilePath, StringComparison.OrdinalIgnoreCase);
                }
                for (int i = 0; i < columns.Length; i++) files.Columns[i].Text = columns[i] + (sortBy.SelectedIndex == i ? descending.Checked ? " ▼" : " ▲" : "");
            }
            finally { files.EndUpdate(); updatingList = false; }
            message.Text = rows.Count + " / " + entries.Count + "개 영상 · 두 번 클릭 또는 Enter로 재생"
                + (inaccessibleFolders > 0 ? " · 접근 불가 폴더 " + inaccessibleFolders + "개" : "")
                + (metadataErrors.Count > 0 ? " · 메타데이터 오류 " + metadataErrors.Count + "개" : "");
        }
        private void UpdateEntry(VideoMetadata value)
        {
            if (scanning) pendingUpdates[value.FilePath] = value;
            if (!entries.ContainsKey(value.FilePath)) return;
            entries[value.FilePath] = value; metadataErrors.Remove(value.FilePath);
            UpdatePerformerFilter(); RenderFiles();
        }
        private bool scanning;
        private readonly Dictionary<string, VideoMetadata> pendingUpdates = new Dictionary<string, VideoMetadata>(StringComparer.OrdinalIgnoreCase);
        private async void RefreshFiles()
        {
            if (!SaveEdits()) return;
            int version = ++scan; string folder = folders.SelectedItem as string; bool recurse = recursive.Checked;
            files.Items.Clear(); images.Images.Clear(); entries.Clear(); thumbnailIndices.Clear(); metadataErrors.Clear(); pendingUpdates.Clear();
            inaccessibleFolders = 0; scanning = false; UpdatePerformerFilter();
            if (folder == null) { RenderFiles(); return; }
            scanning = true; message.Text = "영상 목록을 불러오는 중…";
            try
            {
                var warnings = new List<string>(); var errors = new List<string>();
                var loaded = await Task.Run(() => Enumerate(folder, recurse, warnings).Select(file =>
                {
                    try { return store.Read(file); }
                    catch (Exception) { errors.Add(file); return new VideoMetadata { FilePath = file, Name = Path.GetFileName(file) }; }
                }).ToList());
                if (IsDisposed || version != scan) return;
                scanning = false; inaccessibleFolders = warnings.Count;
                foreach (var value in loaded) entries[value.FilePath] = pendingUpdates.TryGetValue(value.FilePath, out var newer) ? newer : value;
                foreach (var file in errors) if (!pendingUpdates.ContainsKey(file)) metadataErrors.Add(file);
                pendingUpdates.Clear();
                using (var blank = new Bitmap(80, 45)) { using (var g = Graphics.FromImage(blank)) { g.Clear(Color.FromArgb(45, 50, 62)); g.DrawString("▶", Font, Brushes.White, 30, 12); } images.Images.Add(blank); }
                files.ShowItemToolTips = true; UpdatePerformerFilter(); RenderFiles();
                foreach (var value in loaded)
                {
                    string file = value.FilePath;
                    var bitmap = await Task.Run(() => LoadThumbnail(file));
                    if (IsDisposed || version != scan) { bitmap?.Dispose(); return; }
                    if (bitmap != null)
                    {
                        images.Images.Add(bitmap); bitmap.Dispose(); int index = images.Images.Count - 1; thumbnailIndices[file] = index;
                        foreach (ListViewItem item in files.Items) if (string.Equals((string)item.Tag, file, StringComparison.OrdinalIgnoreCase)) { item.ImageIndex = index; break; }
                    }
                }
            }
            catch (Exception ex) { if (!IsDisposed && version == scan) { scanning = false; Error(ex); } }
        }
        private Image LoadThumbnail(string file)
        {
            try
            {
                var value = store.Read(file); string custom = store.ThumbnailPath(value);
                if (custom != null && File.Exists(custom)) using (var source = Image.FromFile(custom)) return new Bitmap(source);
                return ShellThumbnail.Load(file);
            }
            catch { return null; }
        }
        public async void ShowVideo(string file)
        {
            if (!SaveEdits()) return;
            try
            {
                var value = store.Read(file); selectedPath = file; loading = true;
                title.Text = value.Name; path.Text = value.FilePath; comment.Text = value.Comment;
                faceRated.Checked = value.FaceScore.HasValue; faceScore.Value = value.FaceScore ?? 0m;
                bodyRated.Checked = value.BodyScore.HasValue; bodyScore.Value = value.BodyScore ?? 0m;
                country.Text = value.Country;
                performers.Text = string.Join(Environment.NewLine, value.Performers);
                UpdateStats(value);
                history.Text = string.Join(Environment.NewLine, value.WatchHistoryUtc.OrderByDescending(t => t).Select(t => t.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss")));
                loading = false; dirty = false;
                preview.Image?.Dispose(); preview.Image = null;
                var bitmap = await Task.Run(() => LoadThumbnail(file));
                if (IsDisposed || selectedPath != file) { bitmap?.Dispose(); return; }
                preview.Image?.Dispose(); preview.Image = bitmap;
            }
            catch (Exception ex) { loading = false; Error(ex); }
        }
        public void PlaybackRecorded(string file)
        {
            try { UpdateEntry(store.Read(file)); if (selectedPath == file && !dirty) ShowVideo(file); }
            catch (Exception ex) { Error(ex); }
        }
        public bool SaveEdits()
        {
            if (!dirty || selectedPath == null) return true;
            try
            {
                var value = store.Read(selectedPath); value.Name = string.IsNullOrWhiteSpace(title.Text) ? Path.GetFileName(selectedPath) : title.Text.Trim(); value.Comment = comment.Text;
                faceScore.Validate(); bodyScore.Validate();
                value.FaceScore = faceRated.Checked ? faceScore.Value : (decimal?)null;
                value.BodyScore = bodyRated.Checked ? bodyScore.Value : (decimal?)null;
                value.Country = country.Text;
                value.Performers = VideoMetadata.ParsePerformers(performers.Text);
                store.Save(value); dirty = false; UpdateStats(value); UpdateEntry(value); MetadataSaved?.Invoke(value); message.Text = "저장했습니다."; return true;
            }
            catch (Exception ex) { Error(ex); return false; }
        }
        private void ChangeThumbnail()
        {
            if (selectedPath == null) return;
            using (var dialog = new OpenFileDialog { Filter = "이미지|*.png;*.jpg;*.jpeg;*.bmp" })
                if (dialog.ShowDialog(this) == DialogResult.OK) UpdateThumbnail(dialog.FileName);
        }
        private void UpdateThumbnail(string image)
        {
            if (selectedPath == null || !SaveEdits()) return;
            try
            {
                var value = store.Read(selectedPath);
                value.Thumbnail = null;
                if (image != null)
                {
                    Directory.CreateDirectory(store.Root);
                    string name = store.Id(selectedPath) + "-" + Guid.NewGuid().ToString("N") + ".png";
                    using (var source = Image.FromFile(image))
                    using (var resized = new Bitmap(320, 180))
                    {
                        using (var g = Graphics.FromImage(resized))
                        {
                            g.Clear(Color.Black); double scale = Math.Min(320.0 / source.Width, 180.0 / source.Height);
                            int w = (int)(source.Width * scale), h = (int)(source.Height * scale);
                            g.DrawImage(source, (320 - w) / 2, (180 - h) / 2, w, h);
                        }
                        resized.Save(Path.Combine(store.Root, name), System.Drawing.Imaging.ImageFormat.Png);
                    }
                    value.Thumbnail = name;
                }
                store.Save(value); ShowVideo(selectedPath); RefreshFiles();
            }
            catch (Exception ex) { Error(ex); }
        }
    }
}
