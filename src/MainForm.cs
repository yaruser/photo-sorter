using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace PhotoSorter
{
    public sealed class MainForm : Form
    {
        // --- вкладка «Сортировка» ---
        TabControl _tabs;
        TabPage _tabSort;
        TabPage _tabReports;
        TabPage _tabEmpty;

        TextBox _txtSource;
        TextBox _txtDest;
        Button _btnBrowseSource;
        Button _btnBrowseDest;
        CheckBox _chkNear;

        RadioButton _rbMove;
        RadioButton _rbCopy;
        CheckBox _chkRename;
        CheckBox _chkRaw;
        CheckBox _chkVideo;
        CheckBox _chkNoDate;
        ComboBox _cmbMask;
        Label _lblMaskPreview;
        Label _lblMaskHint;
        ToolTip _tips;

        Button _btnStart;
        Button _btnCancel;
        Button _btnOpenDest;
        Button _btnOpenReport;
        Label _lblSummary;
        ProgressBar _progress;
        Label _lblStatus;
        Label _lblProgress;
        RichTextBox _txtLog;

        // --- вкладка «Отчёты» ---
        ListView _lvReports;
        Button _btnRefresh;
        Button _btnOpenReportFile;
        Button _btnOpenReportsFolder;
        Button _btnRollback;
        Label _lblReportsHint;
        WebBrowser _webPreview;
        TextBox _txtReportsDir;
        Button _btnReportsBrowse;
        CheckBox _chkReportsAuto;

        // --- вкладка «Пустые папки» ---
        TextBox _txtEmptyPath;
        Button _btnEmptyBrowse;
        Button _btnScan;
        Button _btnDelete;
        Button _btnEmptyReport;
        Label _lblEmptyCount;
        ListBox _lbEmpty;
        ProgressBar _emptyProgress;
        Label _lblEmptyProgress;

        // --- вкладка «Скриншоты» ---
        TabPage _tabShots;
        TextBox _txtShotPath;
        Button _btnShotBrowse;
        TextBox _txtShotDest;
        Button _btnShotDestBrowse;
        CheckBox _chkShotNear;
        CheckBox _chkShotCopy;
        CheckBox _chkShotByMonth;
        Button _btnShotScan;
        Button _btnShotMove;
        Button _btnShotOpenDest;
        Button _btnShotOpenReport;
        Label _lblShotCount;
        CheckedListBox _clbShots;
        CheckBox _chkShotsSeparate;
        ProgressBar _shotProgress;
        Label _lblShotProgress;
        ScreenshotEngine _shotEngine;
        List<ScreenshotItem> _shotItems = new List<ScreenshotItem>();
        string _lastShotReport = "";

        StatusStrip _status;
        ToolStripStatusLabel _statusText;
        ToolStripStatusLabel _statusVersion;

        SortEngine _engine;
        EmptyEngine _emptyEngine;
        bool _busy;
        DateTime _sortStart = DateTime.Now;
        DateTime _emptyStart = DateTime.Now;
        DateTime _shotStart = DateTime.Now;
        string _lastDestination = "";
        string _lastReport = "";
        string _lastEmptyReport = "";
        string _previewPath = "";
        EmptyDeleteResult _lastEmptyResult;

        public MainForm()
        {
            this.Font = new Font("Segoe UI", 9f);
            this.AutoScaleMode = AutoScaleMode.None;
            this.AutoScaleDimensions = new SizeF(96f, 96f);
            this.ClientSize = new Size(1000, 700);
            this.MinimumSize = new Size(940, 640);
            this.StartPosition = FormStartPosition.CenterScreen;
            this.Text = "Сортировка фотографий — v2.5.0";

            BuildUi();
            LoadSettings();

            try { this.Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); }
            catch { }
            this.FormClosing += MainForm_FormClosing;

            CheckNearChanged(null, null);
            ApplyMaskEnabled();
            ShotNearChanged(null, null);
            RefreshReports();
        }

        // ================================================================
        //  Построение интерфейса
        // ================================================================

        void BuildUi()
        {
            _tabs = new TabControl();
            _tabs.Dock = DockStyle.Fill;
            _tabs.Padding = new Point(14, 5);

            _tabSort = new TabPage("Сортировка");
            _tabReports = new TabPage("Отчёты");
            _tabEmpty = new TabPage("Пустые папки");
            _tabShots = new TabPage("Скриншоты");
            _tabs.TabPages.Add(_tabSort);
            _tabs.TabPages.Add(_tabReports);
            _tabs.TabPages.Add(_tabEmpty);
            _tabs.TabPages.Add(_tabShots);
            _tabs.SelectedIndexChanged += delegate { if (_tabs.SelectedTab == _tabReports) RenderPreview(); };
            _tabSort.Size = new Size(992, 654);
            _tabReports.Size = new Size(992, 654);
            _tabEmpty.Size = new Size(992, 654);
            _tabShots.Size = new Size(992, 654);

            BuildSortTab();
            BuildReportsTab();
            BuildEmptyTab();
            BuildShotsTab();

            _status = new StatusStrip();
            _statusText = new ToolStripStatusLabel("Готово");
            _statusText.Spring = true;
            _statusText.TextAlign = ContentAlignment.MiddleLeft;
            _statusVersion = new ToolStripStatusLabel("v2.5.0");
            _statusVersion.ForeColor = Color.Gray;
            _status.Items.Add(_statusText);
            _status.Items.Add(_statusVersion);

            this.Controls.Add(_tabs);
            this.Controls.Add(_status);
        }

        static Label Lbl(string text, int x, int y, int w)
        {
            Label l = new Label();
            l.Text = text;
            l.AutoSize = false;
            l.Location = new Point(x, y);
            l.Size = new Size(w, 20);
            l.TextAlign = ContentAlignment.MiddleLeft;
            return l;
        }

        static Label SectionLabel(string text, int x, int y, int w)
        {
            Label l = new Label();
            l.Text = text;
            l.Location = new Point(x, y);
            l.Size = new Size(w, 20);
            l.Font = new Font("Segoe UI", 9f, FontStyle.Bold);
            l.ForeColor = Color.FromArgb(70, 70, 95);
            l.TextAlign = ContentAlignment.MiddleLeft;
            return l;
        }

        static GroupBox Group(string text, int x, int y, int w, int h, AnchorStyles anchor)
        {
            GroupBox g = new GroupBox();
            g.Text = text;
            g.Location = new Point(x, y);
            g.Size = new Size(w, h);
            g.Anchor = anchor;
            return g;
        }

        void BuildSortTab()
        {
            _tabSort.BackColor = Color.White;

            GroupBox gbFolders = Group("Папки", 10, 10, 962, 136, AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right);

            gbFolders.Controls.Add(Lbl("Откуда:", 12, 30, 64));
            _txtSource = new TextBox();
            _txtSource.Location = new Point(80, 27);
            _txtSource.Size = new Size(760, 24);
            _txtSource.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            _txtSource.TextChanged += SourceChanged;
            gbFolders.Controls.Add(_txtSource);

            _btnBrowseSource = new Button();
            _btnBrowseSource.Text = "Обзор…";
            _btnBrowseSource.Location = new Point(850, 25);
            _btnBrowseSource.Size = new Size(98, 28);
            _btnBrowseSource.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            _btnBrowseSource.Click += delegate { BrowseInto(_txtSource); };
            gbFolders.Controls.Add(_btnBrowseSource);

            gbFolders.Controls.Add(Lbl("Куда:", 12, 70, 64));
            _txtDest = new TextBox();
            _txtDest.Location = new Point(80, 67);
            _txtDest.Size = new Size(760, 24);
            _txtDest.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            _txtDest.TextChanged += delegate { RefreshReports(); };
            gbFolders.Controls.Add(_txtDest);

            _btnBrowseDest = new Button();
            _btnBrowseDest.Text = "Обзор…";
            _btnBrowseDest.Location = new Point(850, 65);
            _btnBrowseDest.Size = new Size(98, 28);
            _btnBrowseDest.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            _btnBrowseDest.Click += delegate { BrowseInto(_txtDest); };
            gbFolders.Controls.Add(_btnBrowseDest);

            _chkNear = new CheckBox();
            _chkNear.Text = "Класть рядом с исходной папкой: <Откуда>\\Отсортировано";
            _chkNear.Location = new Point(84, 102);
            _chkNear.Size = new Size(520, 24);
            _chkNear.Checked = true;
            _chkNear.CheckedChanged += CheckNearChanged;
            gbFolders.Controls.Add(_chkNear);

            _tabSort.Controls.Add(gbFolders);

            GroupBox gbOptions = Group("Параметры", 10, 154, 962, 172, AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right);
            _tips = new ToolTip();
            _tips.AutoPopDelay = 20000;
            _tips.InitialDelay = 350;
            _tips.ReshowDelay = 150;

            // --- Что сделать с файлами ---
            gbOptions.Controls.Add(SectionLabel("Что сделать с файлами:", 14, 24, 175));

            _rbMove = new RadioButton();
            _rbMove.Text = "Перенести (оригиналы переедут)";
            _rbMove.Location = new Point(192, 24);
            _rbMove.Size = new Size(250, 22);
            _rbMove.Checked = true;
            gbOptions.Controls.Add(_rbMove);
            _tips.SetToolTip(_rbMove, "Файлы переедут в новые папки. В исходной папке их больше не будет.");

            _rbCopy = new RadioButton();
            _rbCopy.Text = "Скопировать (оригиналы останутся)";
            _rbCopy.Location = new Point(452, 24);
            _rbCopy.Size = new Size(300, 22);
            gbOptions.Controls.Add(_rbCopy);
            _tips.SetToolTip(_rbCopy, "Файлы будут скопированы в новые папки, а в исходной папке оригиналы останутся.");

            // --- Какие файлы обрабатывать ---
            gbOptions.Controls.Add(SectionLabel("Какие файлы обрабатывать:", 14, 54, 190));

            _chkRaw = new CheckBox();
            _chkRaw.Text = "RAW-файлы (ARW, CR2, NEF…)";
            _chkRaw.Location = new Point(210, 54);
            _chkRaw.Size = new Size(240, 22);
            _chkRaw.Checked = true;
            gbOptions.Controls.Add(_chkRaw);
            _tips.SetToolTip(_chkRaw, "Файлы фотоаппарата в формате RAW (.ARW, .CR2, .NEF и др.). Если снять галочку — они останутся в исходной папке.");

            _chkVideo = new CheckBox();
            _chkVideo.Text = "Видео (MP4, MOV, AVI…)";
            _chkVideo.Location = new Point(456, 54);
            _chkVideo.Size = new Size(210, 22);
            _chkVideo.Checked = true;
            gbOptions.Controls.Add(_chkVideo);
            _tips.SetToolTip(_chkVideo, "Видеофайлы раскладываются по датам так же, как фото. Если снять галочку — видео останется на месте, его не тронут.");

            Label lblAlways = new Label();
            lblAlways.Text = "картинки JPG, PNG, TIFF обрабатываются всегда";
            lblAlways.Location = new Point(676, 56);
            lblAlways.Size = new Size(280, 20);
            lblAlways.ForeColor = Color.Gray;
            lblAlways.AutoEllipsis = true;
            gbOptions.Controls.Add(lblAlways);

            // --- Куда складывать особые файлы ---
            gbOptions.Controls.Add(SectionLabel("Куда складывать:", 14, 84, 175));

            _chkShotsSeparate = new CheckBox();
            _chkShotsSeparate.Text = "Скриншоты — в отдельную папку «_Скриншоты»";
            _chkShotsSeparate.Location = new Point(192, 84);
            _chkShotsSeparate.Size = new Size(390, 22);
            gbOptions.Controls.Add(_chkShotsSeparate);
            _tips.SetToolTip(_chkShotsSeparate, "Скриншоты не будут раскладываться по датам, а соберутся в отдельной папке «_Скриншоты» внутри папки результата.");

            _chkNoDate = new CheckBox();
            _chkNoDate.Text = "Снимки без даты — в папку «_Без даты»";
            _chkNoDate.Location = new Point(590, 84);
            _chkNoDate.Size = new Size(330, 22);
            gbOptions.Controls.Add(_chkNoDate);
            _tips.SetToolTip(_chkNoDate, "Если у файла не удалось определить ни дату съёмки, ни дату файла, он попадёт в папку «_Без даты» вместо папок по датам.");

            // --- Имена файлов ---
            gbOptions.Controls.Add(SectionLabel("Имена файлов:", 14, 114, 120));

            _chkRename = new CheckBox();
            _chkRename.Text = "Переименовывать:";
            _chkRename.Location = new Point(140, 114);
            _chkRename.Size = new Size(170, 22);
            _chkRename.Checked = true;
            _chkRename.CheckedChanged += delegate { ApplyMaskEnabled(); };
            gbOptions.Controls.Add(_chkRename);
            _tips.SetToolTip(_chkRename, "Добавлять к имени файла дату и время съёмки по маске справа. Если снять галочку — имена файлов останутся прежними.");

            _cmbMask = new ComboBox();
            _cmbMask.Location = new Point(315, 113);
            _cmbMask.Size = new Size(330, 24);
            _cmbMask.DropDownStyle = ComboBoxStyle.DropDown;
            _cmbMask.Font = new Font("Consolas", 9.5f);
            _cmbMask.Items.AddRange(new object[]
            {
                "{name}_{date}_{time}",
                "{date}_{time}_{name}",
                "{date}_{time}",
                "{date}_{name}",
                "{date}",
                "Фото_{date}_{time}",
                "{year}-{month}-{day} {hour}-{minute} {name}",
                "{name}"
            });
            _cmbMask.TextChanged += delegate { UpdateMaskPreview(); };
            gbOptions.Controls.Add(_cmbMask);
            _cmbMask.Text = SortEngine.DefaultMask;
            _tips.SetToolTip(_cmbMask, "Шаблон имени. {name} — исходное имя, {date} — дата (2021-07-27), {time} — время (18-25-40). Можно выбрать готовый вариант или вписать свой текст.");

            _lblMaskPreview = new Label();
            _lblMaskPreview.Location = new Point(652, 116);
            _lblMaskPreview.Size = new Size(294, 20);
            _lblMaskPreview.ForeColor = Color.FromArgb(70, 70, 70);
            _lblMaskPreview.AutoEllipsis = true;
            _lblMaskPreview.TextAlign = ContentAlignment.MiddleLeft;
            gbOptions.Controls.Add(_lblMaskPreview);

            _lblMaskHint = new Label();
            _lblMaskHint.Location = new Point(140, 142);
            _lblMaskHint.Size = new Size(806, 20);
            _lblMaskHint.ForeColor = Color.Gray;
            _lblMaskHint.AutoEllipsis = true;
            _lblMaskHint.Text = "Теги: {name} — имя, {date} — дата, {time} — время; ещё {year} {month} {day} {hour} {minute} {second}. Можно добавить свой текст.";
            gbOptions.Controls.Add(_lblMaskHint);

            _tabSort.Controls.Add(gbOptions);

            GroupBox gbWork = Group("Ход работы", 10, 330, 962, 288, AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right);

            _btnStart = new Button();
            _btnStart.Text = "Разложить фото";
            _btnStart.Location = new Point(12, 24);
            _btnStart.Size = new Size(170, 34);
            _btnStart.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
            _btnStart.Click += BtnStart_Click;
            gbWork.Controls.Add(_btnStart);

            _btnCancel = new Button();
            _btnCancel.Text = "Отмена";
            _btnCancel.Location = new Point(190, 24);
            _btnCancel.Size = new Size(90, 34);
            _btnCancel.Enabled = false;
            _btnCancel.Click += BtnCancel_Click;
            gbWork.Controls.Add(_btnCancel);

            _btnOpenDest = new Button();
            _btnOpenDest.Text = "Открыть папку";
            _btnOpenDest.Location = new Point(292, 24);
            _btnOpenDest.Size = new Size(150, 34);
            _btnOpenDest.Click += delegate { OpenPath(GetDestination()); };
            gbWork.Controls.Add(_btnOpenDest);

            _btnOpenReport = new Button();
            _btnOpenReport.Text = "Открыть отчёт";
            _btnOpenReport.Location = new Point(452, 24);
            _btnOpenReport.Size = new Size(160, 34);
            _btnOpenReport.Enabled = false;
            _btnOpenReport.Click += delegate { OpenPath(_lastReport); };
            gbWork.Controls.Add(_btnOpenReport);

            _lblSummary = new Label();
            _lblSummary.Location = new Point(626, 30);
            _lblSummary.Size = new Size(320, 22);
            _lblSummary.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            _lblSummary.TextAlign = ContentAlignment.MiddleLeft;
            _lblSummary.ForeColor = Color.FromArgb(60, 60, 60);
            gbWork.Controls.Add(_lblSummary);

            _progress = new ProgressBar();
            _progress.Location = new Point(12, 68);
            _progress.Size = new Size(760, 16);
            _progress.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            gbWork.Controls.Add(_progress);

            _lblProgress = new Label();
            _lblProgress.Location = new Point(780, 66);
            _lblProgress.Size = new Size(166, 20);
            _lblProgress.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            _lblProgress.TextAlign = ContentAlignment.MiddleRight;
            _lblProgress.Font = new Font("Segoe UI", 9f, FontStyle.Bold);
            _lblProgress.ForeColor = Color.FromArgb(40, 90, 60);
            _lblProgress.Text = "";
            gbWork.Controls.Add(_lblProgress);

            _lblStatus = new Label();
            _lblStatus.Location = new Point(12, 88);
            _lblStatus.Size = new Size(934, 20);
            _lblStatus.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            _lblStatus.Text = "Выберите папку с фото и нажмите «Разложить фото».";
            _lblStatus.ForeColor = Color.FromArgb(90, 90, 90);
            gbWork.Controls.Add(_lblStatus);

            _txtLog = new RichTextBox();
            _txtLog.Location = new Point(12, 112);
            _txtLog.Size = new Size(934, 214);
            _txtLog.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            _txtLog.ReadOnly = true;
            _txtLog.ScrollBars = RichTextBoxScrollBars.Both;
            _txtLog.WordWrap = false;
            _txtLog.BackColor = Color.FromArgb(250, 250, 250);
            _txtLog.Font = new Font("Consolas", 8.25f);
            _txtLog.DetectUrls = false;
            gbWork.Controls.Add(_txtLog);

            _tabSort.Controls.Add(gbWork);

            MakeDropTarget(_txtSource, delegate (string p) { _txtSource.Text = p; });
            MakeDropTarget(_txtDest, delegate (string p) { _chkNear.Checked = false; _txtDest.Text = p; });
            EnableFormDrop();
        }

        void BuildReportsTab()
        {
            _tabReports.BackColor = Color.White;

            _btnRefresh = new Button();
            _btnRefresh.Text = "Обновить";
            _btnRefresh.Location = new Point(12, 12);
            _btnRefresh.Size = new Size(110, 30);
            _btnRefresh.Click += delegate { RefreshReports(); };
            _tabReports.Controls.Add(_btnRefresh);

            _btnOpenReportFile = new Button();
            _btnOpenReportFile.Text = "Открыть в браузере";
            _btnOpenReportFile.Location = new Point(130, 12);
            _btnOpenReportFile.Size = new Size(160, 30);
            _btnOpenReportFile.Click += delegate { OpenSelectedReport(); };
            _tabReports.Controls.Add(_btnOpenReportFile);

            _btnOpenReportsFolder = new Button();
            _btnOpenReportsFolder.Text = "Открыть папку";
            _btnOpenReportsFolder.Location = new Point(298, 12);
            _btnOpenReportsFolder.Size = new Size(130, 30);
            _btnOpenReportsFolder.Click += delegate { OpenPath(GetReportsDir(GetDestination())); };
            _tabReports.Controls.Add(_btnOpenReportsFolder);

            _btnRollback = new Button();
            _btnRollback.Text = "Отменить по журналу";
            _btnRollback.Location = new Point(436, 12);
            _btnRollback.Size = new Size(180, 30);
            _btnRollback.Click += BtnRollback_Click;
            _tabReports.Controls.Add(_btnRollback);

            _lblReportsHint = new Label();
            _lblReportsHint.Location = new Point(626, 18);
            _lblReportsHint.Size = new Size(336, 20);
            _lblReportsHint.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            _lblReportsHint.ForeColor = Color.Gray;
            _lblReportsHint.AutoEllipsis = true;
            _lblReportsHint.Text = "Отчёты и журналы из папки «_Отчёты»";
            _tabReports.Controls.Add(_lblReportsHint);

            _tabReports.Controls.Add(Lbl("Папка отчётов:", 12, 56, 110));

            _txtReportsDir = new TextBox();
            _txtReportsDir.Location = new Point(126, 53);
            _txtReportsDir.Size = new Size(536, 24);
            _txtReportsDir.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            _tabReports.Controls.Add(_txtReportsDir);

            _btnReportsBrowse = new Button();
            _btnReportsBrowse.Text = "Обзор…";
            _btnReportsBrowse.Location = new Point(668, 51);
            _btnReportsBrowse.Size = new Size(90, 28);
            _btnReportsBrowse.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            _btnReportsBrowse.Click += delegate { PickReportsDir(); };
            _tabReports.Controls.Add(_btnReportsBrowse);

            _chkReportsAuto = new CheckBox();
            _chkReportsAuto.Text = "рядом с результатом";
            _chkReportsAuto.Location = new Point(770, 54);
            _chkReportsAuto.Size = new Size(180, 22);
            _chkReportsAuto.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            _chkReportsAuto.Checked = true;
            _chkReportsAuto.CheckedChanged += delegate { UpdateReportsPathDisplay(); RefreshReports(); };
            _tabReports.Controls.Add(_chkReportsAuto);

            SplitContainer split = new SplitContainer();
            split.Location = new Point(12, 92);
            split.Size = new Size(952, 514);
            split.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            split.SplitterDistance = 400;
            split.Panel1.BackColor = Color.White;
            split.Panel2.BackColor = Color.White;
            _tabReports.Controls.Add(split);

            _lvReports = new ListView();
            _lvReports.Dock = DockStyle.Fill;
            _lvReports.View = View.Details;
            _lvReports.FullRowSelect = true;
            _lvReports.MultiSelect = false;
            _lvReports.HideSelection = false;
            _lvReports.ShowItemToolTips = true;
            _lvReports.Columns.Add("Дата", 100);
            _lvReports.Columns.Add("Тип", 62);
            _lvReports.Columns.Add("Файл", 220);
            _lvReports.DoubleClick += delegate { OpenSelectedReport(); };
            _lvReports.SelectedIndexChanged += delegate { PreviewSelected(); };
            split.Panel1.Controls.Add(_lvReports);

            _webPreview = new WebBrowser();
            _webPreview.Dock = DockStyle.Fill;
            _webPreview.AllowWebBrowserDrop = false;
            _webPreview.IsWebBrowserContextMenuEnabled = false;
            _webPreview.ScriptErrorsSuppressed = true;
            _webPreview.Navigating += WebPreviewNavigating;
            split.Panel2.Controls.Add(_webPreview);
        }

        void WebPreviewNavigating(object sender, WebBrowserNavigatingEventArgs e)
        {
            string scheme = e.Url == null ? "" : e.Url.Scheme;
            if (scheme != "file" && scheme != "about") e.Cancel = true;
        }

        void BuildEmptyTab()
        {
            _tabEmpty.BackColor = Color.White;

            GroupBox gbPath = Group("Папка", 10, 10, 962, 74, AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right);

            gbPath.Controls.Add(Lbl("Путь:", 12, 30, 44));
            _txtEmptyPath = new TextBox();
            _txtEmptyPath.Location = new Point(58, 27);
            _txtEmptyPath.Size = new Size(780, 24);
            _txtEmptyPath.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            gbPath.Controls.Add(_txtEmptyPath);

            _btnEmptyBrowse = new Button();
            _btnEmptyBrowse.Text = "Обзор…";
            _btnEmptyBrowse.Location = new Point(850, 25);
            _btnEmptyBrowse.Size = new Size(98, 28);
            _btnEmptyBrowse.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            _btnEmptyBrowse.Click += delegate { BrowseInto(_txtEmptyPath); };
            gbPath.Controls.Add(_btnEmptyBrowse);

            _tabEmpty.Controls.Add(gbPath);

            _btnScan = new Button();
            _btnScan.Text = "Найти пустые";
            _btnScan.Location = new Point(10, 96);
            _btnScan.Size = new Size(150, 32);
            _btnScan.Click += BtnScan_Click;
            _tabEmpty.Controls.Add(_btnScan);

            _btnDelete = new Button();
            _btnDelete.Text = "Удалить пустые";
            _btnDelete.Location = new Point(168, 96);
            _btnDelete.Size = new Size(170, 32);
            _btnDelete.Enabled = false;
            _btnDelete.Click += BtnDelete_Click;
            _tabEmpty.Controls.Add(_btnDelete);

            _btnEmptyReport = new Button();
            _btnEmptyReport.Text = "Открыть отчёт";
            _btnEmptyReport.Location = new Point(346, 96);
            _btnEmptyReport.Size = new Size(150, 32);
            _btnEmptyReport.Enabled = false;
            _btnEmptyReport.Click += delegate { OpenPath(_lastEmptyReport); };
            _tabEmpty.Controls.Add(_btnEmptyReport);

            _lblEmptyCount = new Label();
            _lblEmptyCount.Location = new Point(510, 102);
            _lblEmptyCount.Size = new Size(460, 20);
            _lblEmptyCount.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            _lblEmptyCount.ForeColor = Color.FromArgb(90, 90, 90);
            _lblEmptyCount.Text = "Укажите папку и нажмите «Найти пустые».";
            _tabEmpty.Controls.Add(_lblEmptyCount);

            _emptyProgress = new ProgressBar();
            _emptyProgress.Location = new Point(10, 136);
            _emptyProgress.Size = new Size(760, 16);
            _emptyProgress.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            _tabEmpty.Controls.Add(_emptyProgress);

            _lblEmptyProgress = new Label();
            _lblEmptyProgress.Location = new Point(780, 134);
            _lblEmptyProgress.Size = new Size(184, 20);
            _lblEmptyProgress.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            _lblEmptyProgress.TextAlign = ContentAlignment.MiddleRight;
            _lblEmptyProgress.Font = new Font("Segoe UI", 9f, FontStyle.Bold);
            _lblEmptyProgress.ForeColor = Color.FromArgb(40, 90, 60);
            _lblEmptyProgress.Text = "";
            _tabEmpty.Controls.Add(_lblEmptyProgress);

            _lbEmpty = new ListBox();
            _lbEmpty.Location = new Point(10, 162);
            _lbEmpty.Size = new Size(954, 368);
            _lbEmpty.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            _lbEmpty.HorizontalScrollbar = true;
            _lbEmpty.Font = new Font("Consolas", 8.5f);
            _tabEmpty.Controls.Add(_lbEmpty);

            MakeDropTarget(_txtEmptyPath, delegate (string p) { _txtEmptyPath.Text = p; });
        }

        void BuildShotsTab()
        {
            _tabShots.BackColor = Color.White;

            GroupBox gbFolders = Group("Папки", 10, 10, 962, 114, AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right);

            gbFolders.Controls.Add(Lbl("Откуда:", 12, 30, 64));
            _txtShotPath = new TextBox();
            _txtShotPath.Location = new Point(80, 27);
            _txtShotPath.Size = new Size(760, 24);
            _txtShotPath.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            _txtShotPath.TextChanged += delegate { if (_chkShotNear != null && _chkShotNear.Checked) UpdateShotDestFromSource(); };
            gbFolders.Controls.Add(_txtShotPath);

            _btnShotBrowse = new Button();
            _btnShotBrowse.Text = "Обзор…";
            _btnShotBrowse.Location = new Point(850, 25);
            _btnShotBrowse.Size = new Size(98, 28);
            _btnShotBrowse.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            _btnShotBrowse.Click += delegate { BrowseInto(_txtShotPath); };
            gbFolders.Controls.Add(_btnShotBrowse);

            gbFolders.Controls.Add(Lbl("Куда:", 12, 70, 64));
            _txtShotDest = new TextBox();
            _txtShotDest.Location = new Point(80, 67);
            _txtShotDest.Size = new Size(760, 24);
            _txtShotDest.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            gbFolders.Controls.Add(_txtShotDest);

            _btnShotDestBrowse = new Button();
            _btnShotDestBrowse.Text = "Обзор…";
            _btnShotDestBrowse.Location = new Point(850, 65);
            _btnShotDestBrowse.Size = new Size(98, 28);
            _btnShotDestBrowse.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            _btnShotDestBrowse.Click += delegate { PickShotDest(); };
            gbFolders.Controls.Add(_btnShotDestBrowse);

            _chkShotNear = new CheckBox();
            _chkShotNear.Text = "Класть рядом: <Откуда>\\_Скриншоты";
            _chkShotNear.Location = new Point(84, 98);
            _chkShotNear.Size = new Size(380, 22);
            _chkShotNear.Checked = true;
            _chkShotNear.CheckedChanged += ShotNearChanged;
            gbFolders.Controls.Add(_chkShotNear);

            _tabShots.Controls.Add(gbFolders);

            _btnShotScan = new Button();
            _btnShotScan.Text = "Найти скриншоты";
            _btnShotScan.Location = new Point(10, 136);
            _btnShotScan.Size = new Size(160, 32);
            _btnShotScan.Click += BtnShotScan_Click;
            _tabShots.Controls.Add(_btnShotScan);

            _btnShotMove = new Button();
            _btnShotMove.Text = "Перенести выбранные";
            _btnShotMove.Location = new Point(178, 136);
            _btnShotMove.Size = new Size(190, 32);
            _btnShotMove.Enabled = false;
            _btnShotMove.Click += BtnShotMove_Click;
            _tabShots.Controls.Add(_btnShotMove);

            _btnShotOpenDest = new Button();
            _btnShotOpenDest.Text = "Открыть папку";
            _btnShotOpenDest.Location = new Point(376, 136);
            _btnShotOpenDest.Size = new Size(140, 32);
            _btnShotOpenDest.Click += delegate { OpenPath(GetShotDest()); };
            _tabShots.Controls.Add(_btnShotOpenDest);

            _btnShotOpenReport = new Button();
            _btnShotOpenReport.Text = "Открыть отчёт";
            _btnShotOpenReport.Location = new Point(524, 136);
            _btnShotOpenReport.Size = new Size(140, 32);
            _btnShotOpenReport.Enabled = false;
            _btnShotOpenReport.Click += delegate { OpenPath(_lastShotReport); };
            _tabShots.Controls.Add(_btnShotOpenReport);

            _lblShotCount = new Label();
            _lblShotCount.Location = new Point(674, 142);
            _lblShotCount.Size = new Size(292, 20);
            _lblShotCount.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            _lblShotCount.ForeColor = Color.FromArgb(90, 90, 90);
            _lblShotCount.AutoEllipsis = true;
            _lblShotCount.Text = "Укажите папку и нажмите «Найти скриншоты».";
            _tabShots.Controls.Add(_lblShotCount);

            _chkShotCopy = new CheckBox();
            _chkShotCopy.Text = "копировать (оригиналы остаются)";
            _chkShotCopy.Location = new Point(10, 176);
            _chkShotCopy.Size = new Size(250, 22);
            _tabShots.Controls.Add(_chkShotCopy);

            _chkShotByMonth = new CheckBox();
            _chkShotByMonth.Text = "раскладывать по годам-месяцам внутри папки скриншотов";
            _chkShotByMonth.Location = new Point(270, 176);
            _chkShotByMonth.Size = new Size(430, 22);
            _tabShots.Controls.Add(_chkShotByMonth);

            _shotProgress = new ProgressBar();
            _shotProgress.Location = new Point(10, 206);
            _shotProgress.Size = new Size(760, 16);
            _shotProgress.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            _tabShots.Controls.Add(_shotProgress);

            _lblShotProgress = new Label();
            _lblShotProgress.Location = new Point(780, 204);
            _lblShotProgress.Size = new Size(184, 20);
            _lblShotProgress.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            _lblShotProgress.TextAlign = ContentAlignment.MiddleRight;
            _lblShotProgress.Font = new Font("Segoe UI", 9f, FontStyle.Bold);
            _lblShotProgress.ForeColor = Color.FromArgb(40, 90, 60);
            _lblShotProgress.Text = "";
            _tabShots.Controls.Add(_lblShotProgress);

            _clbShots = new CheckedListBox();
            _clbShots.Location = new Point(10, 232);
            _clbShots.Size = new Size(954, 274);
            _clbShots.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            _clbShots.CheckOnClick = true;
            _clbShots.HorizontalScrollbar = true;
            _clbShots.Font = new Font("Consolas", 8.5f);
            _tabShots.Controls.Add(_clbShots);

            MakeDropTarget(_txtShotPath, delegate (string p) { _txtShotPath.Text = p; });
            MakeDropTarget(_txtShotDest, delegate (string p) { _chkShotNear.Checked = false; _txtShotDest.Text = p; });
        }

        // ================================================================
        //  Drag & drop папок
        // ================================================================

        static bool TryGetDroppedFolder(DragEventArgs e, out string folder)
        {
            folder = null;
            if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return false;
            string[] items = (string[])e.Data.GetData(DataFormats.FileDrop);
            if (items == null || items.Length == 0) return false;
            if (!Directory.Exists(items[0])) return false;
            folder = items[0];
            return true;
        }

        void MakeDropTarget(TextBox box, Action<string> apply)
        {
            box.AllowDrop = true;
            box.DragEnter += delegate (object s, DragEventArgs e)
            {
                string folder;
                if (TryGetDroppedFolder(e, out folder)) e.Effect = DragDropEffects.Copy;
                else e.Effect = DragDropEffects.None;
            };
            box.DragDrop += delegate (object s, DragEventArgs e)
            {
                string folder;
                if (TryGetDroppedFolder(e, out folder)) apply(folder);
            };
        }

        void EnableFormDrop()
        {
            this.AllowDrop = true;
            this.DragEnter += delegate (object s, DragEventArgs e)
            {
                string folder;
                if (TryGetDroppedFolder(e, out folder)) e.Effect = DragDropEffects.Copy;
                else e.Effect = DragDropEffects.None;
            };
            this.DragDrop += delegate (object s, DragEventArgs e)
            {
                string folder;
                if (!TryGetDroppedFolder(e, out folder)) return;
                Point p = this.PointToClient(new Point(e.X, e.Y));
                Control c = this.GetChildAtPoint(p);
                TextBox box = FindTextBox(c);
                if (box == _txtDest) { _chkNear.Checked = false; }
                if (box != null) box.Text = folder;
                else _txtSource.Text = folder;
            };
        }

        TextBox FindTextBox(Control c)
        {
            while (c != null)
            {
                TextBox tb = c as TextBox;
                if (tb != null) return tb;
                c = c.Parent;
            }
            return null;
        }

        // ================================================================
        //  Обработчики
        // ================================================================

        void SourceChanged(object sender, EventArgs e)
        {
            if (_chkNear != null && _chkNear.Checked) CheckNearChanged(null, null);
        }

        void CheckNearChanged(object sender, EventArgs e)
        {
            if (_chkNear == null) return;
            bool near = _chkNear.Checked;
            _txtDest.Enabled = !near;
            _btnBrowseDest.Enabled = !near;
            if (near)
            {
                string src = _txtSource.Text.Trim();
                _txtDest.Text = src.Length == 0 ? "" : Path.Combine(src, "Отсортировано");
            }
            RefreshReports();
        }

        void ApplyMaskEnabled()
        {
            if (_cmbMask == null) return;
            bool on = _chkRename.Checked;
            _cmbMask.Enabled = on;
            _lblMaskHint.Enabled = on;
            UpdateMaskPreview();
        }

        void UpdateMaskPreview()
        {
            if (_lblMaskPreview == null || _cmbMask == null) return;
            if (_chkRename == null || !_chkRename.Checked)
            {
                _lblMaskPreview.Text = "имена файлов не меняются";
                return;
            }
            string mask = _cmbMask.Text.Trim();
            if (mask.Length == 0) mask = SortEngine.DefaultMask;
            _lblMaskPreview.Text = "Пример: " + SortEngine.PreviewName(mask) + ".JPG";
        }

        void BrowseInto(TextBox box)        {
            using (FolderBrowserDialog dlg = new FolderBrowserDialog())
            {
                dlg.Description = "Выберите папку";
                dlg.ShowNewFolderButton = true;
                string cur = box.Text.Trim();
                if (Directory.Exists(cur)) dlg.SelectedPath = cur;
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                if (box == _txtDest) _chkNear.Checked = false;
                box.Text = dlg.SelectedPath;
            }
        }

        string GetDestination()
        {
            string src = _txtSource.Text.Trim();
            if (_chkNear != null && _chkNear.Checked)
                return src.Length == 0 ? "" : Path.Combine(src, "Отсортировано");
            return _txtDest.Text.Trim();
        }

        void SetBusy(bool busy)
        {
            _busy = busy;
            _btnStart.Enabled = !busy;
            _btnCancel.Enabled = busy;
            _btnBrowseSource.Enabled = !busy;
            _btnBrowseDest.Enabled = !busy && !_chkNear.Checked;
            _chkNear.Enabled = !busy;
            _rbMove.Enabled = !busy;
            _rbCopy.Enabled = !busy;
            _chkRename.Enabled = !busy;
            _chkRaw.Enabled = !busy;
            _chkVideo.Enabled = !busy;
            _chkNoDate.Enabled = !busy;
            if (_cmbMask != null) _cmbMask.Enabled = !busy && _chkRename.Checked;
            if (!busy) ApplyMaskEnabled();
            if (_btnShotScan != null)
            {
                _btnShotScan.Enabled = !busy;
                _btnShotMove.Enabled = !busy && _clbShots.Items.Count > 0;
                _btnShotBrowse.Enabled = !busy;
                _btnShotDestBrowse.Enabled = !busy && !_chkShotNear.Checked;
                _chkShotNear.Enabled = !busy;
                _chkShotCopy.Enabled = !busy;
                _chkShotByMonth.Enabled = !busy;
            }
            if (!busy)
            {
                Cursor = Cursors.Default;
            }
            else
            {
                Cursor = Cursors.WaitCursor;
            }
        }

        async void BtnStart_Click(object sender, EventArgs e)
        {
            if (_busy) return;

            string src = _txtSource.Text.Trim();
            string dst = GetDestination();

            if (src.Length == 0 || !Directory.Exists(src))
            {
                MessageBox.Show(this, "Укажите существующую папку с фотографиями.", "Нет папки с фото",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            if (dst.Length == 0)
            {
                MessageBox.Show(this, "Укажите папку, куда складывать результат.", "Нет папки результата",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            if (string.Equals(src.TrimEnd('\\'), dst.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
            {
                MessageBox.Show(this, "Папка результата совпадает с исходной. Выберите другую папку.", "Проверьте пути",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            SortOptions opt = new SortOptions();
            opt.Source = src;
            opt.Destination = dst;
            opt.Copy = _rbCopy.Checked;
            opt.Rename = _chkRename.Checked;
            opt.NameMask = _cmbMask.Text.Trim();
            opt.IncludeRaw = _chkRaw.Checked;
            opt.IncludeVideo = _chkVideo.Checked;
            opt.SeparateNoDate = _chkNoDate.Checked;
            opt.SeparateScreenshots = _chkShotsSeparate.Checked;
            opt.CheckArchive = true;

            SetBusy(true);
            _sortStart = DateTime.Now;
            _progress.Style = ProgressBarStyle.Continuous;
            _progress.Value = 0;
            _lblProgress.Text = "0%";
            _lblStatus.Text = "Поиск файлов...";
            _txtLog.Clear();
            _lastDestination = dst;
            _btnOpenReport.Enabled = false;
            _lblSummary.Text = "";
            AppendLog("Источник: " + src);
            AppendLog("Результат: " + dst);
            AppendLog(opt.Copy ? "Режим: копирование" : "Режим: перемещение");
            AppendLog("");

            _engine = new SortEngine(new Progress<ProgressInfo>(OnSortProgress));
            try
            {
                SortResult res = await Task.Run(() => _engine.Run(opt));
                FinishSort(res, opt);
            }
            catch (Exception ex)
            {
                AppendLog("ОШИБКА: " + ex.Message, true);
                MessageBox.Show(this, ex.Message, "Ошибка сортировки", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                SetBusy(false);
                RefreshReports();
                SelectReport(_lastReport);
            }
        }

        // «осталось ~1:20» по прошедшему времени и проценту
        static string FormatEta(double elapsedSec, double percent)
        {
            if (percent <= 0.5) return "";
            if (percent >= 99.5) return " · готово";
            double remain = elapsedSec * (100.0 - percent) / percent;
            if (double.IsNaN(remain) || double.IsInfinity(remain) || remain < 1 || remain > 24 * 3600) return "";
            int sec = (int)Math.Round(remain);
            if (sec < 60) return " · осталось ~" + sec + " с";
            int m = sec / 60;
            int s = sec % 60;
            if (m >= 60) return " · осталось ~" + (m / 60) + " ч " + (m % 60) + " мин";
            return " · осталось ~" + m + ":" + s.ToString("00");
        }

        static void ApplyProgress(ProgressBar bar, Label info, DateTime start, ProgressInfo p)
        {
            if (bar == null) return;
            if (p.Percent < 0)
            {
                if (bar.Style != ProgressBarStyle.Marquee) bar.Style = ProgressBarStyle.Marquee;
                if (info != null && info.Text.Length > 12) info.Text = "…";
                return;
            }
            if (bar.Style != ProgressBarStyle.Continuous) bar.Style = ProgressBarStyle.Continuous;
            int v = (int)Math.Round(Math.Max(0, Math.Min(100, p.Percent)));
            if (bar.Value != v) bar.Value = v;
            if (info != null)
            {
                double elapsed = (DateTime.Now - start).TotalSeconds;
                info.Text = v + "%" + FormatEta(elapsed, p.Percent);
            }
        }

        void OnSortProgress(ProgressInfo p)
        {
            if (p.Status != null && p.Status.Length > 0)
            {
                _lblStatus.Text = p.Status;
                _statusText.Text = p.Status;
            }
            ApplyProgress(_progress, _lblProgress, _sortStart, p);
            if (p.LogLine != null) AppendLog(p.LogLine, p.IsError);
        }

        void OnShotProgress(ProgressInfo p)
        {
            if (p.Status != null && p.Status.Length > 0)
            {
                _lblShotCount.Text = p.Status;
                _statusText.Text = p.Status;
            }
            ApplyProgress(_shotProgress, _lblShotProgress, _shotStart, p);
        }

        void OnEmptyProgress(ProgressInfo p)
        {
            if (p.Status != null && p.Status.Length > 0)
            {
                _lblEmptyCount.Text = p.Status;
                _statusText.Text = p.Status;
            }
            ApplyProgress(_emptyProgress, _lblEmptyProgress, _emptyStart, p);
        }

        void OnStatusProgress(ProgressInfo p)
        {
            if (p.Status != null && p.Status.Length > 0) _statusText.Text = p.Status;
        }

        void AppendLog(string line, bool isError = false)
        {
            if (line == null) return;
            if (isError)
            {
                _txtLog.SelectionColor = Color.Firebrick;
                _txtLog.AppendText(line + Environment.NewLine);
                _txtLog.SelectionColor = _txtLog.ForeColor;
            }
            else
            {
                _txtLog.AppendText(line + Environment.NewLine);
            }
        }

        void FinishSort(SortResult res, SortOptions opt)
        {
            string stamp = DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss", CultureInfo.InvariantCulture);
            string dest = opt.Destination;
            string reportsDir = GetReportsDir(dest);
            string journal = Path.Combine(reportsDir, "Сортировка_" + stamp + ".csv");
            string report = Path.Combine(reportsDir, "Сортировка_" + stamp + ".html");

            try
            {
                PathUtil.EnsureDir(reportsDir);
                ReportWriter.WriteSortJournal(res, journal);
                res.JournalPath = journal;
                ReportWriter.WriteSortReport(res, opt, report);
                res.ReportPath = report;
                _lastReport = report;
                _btnOpenReport.Enabled = true;
            }
            catch (Exception ex)
            {
                AppendLog("Не удалось сохранить отчёт/журнал: " + ex.Message, true);
            }

            _lblSummary.Text = string.Format(CultureInfo.InvariantCulture,
                "Разложено: {0} · дублей: {1} · ошибок: {2}", res.SortedFiles, res.Duplicates, res.Errors);
            _statusText.Text = string.Format(CultureInfo.InvariantCulture,
                "Готово: разложено {0}, дублей {1}, пропущено {2}, ошибок {3}",
                res.SortedFiles, res.Duplicates, res.Skipped, res.Errors);

            AppendLog("");
            AppendLog(string.Format(CultureInfo.InvariantCulture,
                "Итого: файлов {0}, разложено {1}, дублей {2}, пропущено {3}, ошибок {4}",
                res.Total, res.SortedFiles, res.Duplicates, res.Skipped, res.Errors));

            if (res.Cancelled) AppendLog("Операция прервана пользователем.", true);
            if (res.Errors > 0)
                MessageBox.Show(this, "Часть файлов не удалось обработать. Подробности — в отчёте и в журнале работы.",
                    "Есть ошибки", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        void BtnCancel_Click(object sender, EventArgs e)
        {
            if (_engine != null) _engine.CancelRequested = true;
            if (_emptyEngine != null) _emptyEngine.CancelRequested = true;
            if (_shotEngine != null) _shotEngine.CancelRequested = true;
            _lblStatus.Text = "Останавливаюсь после текущего файла...";
        }

        // ================================================================
        //  Отчёты
        // ================================================================

        void RefreshReports()
        {
            if (_lvReports == null) return;
            UpdateReportsPathDisplay();

            List<string> files = new List<string>();
            List<string> roots = GetReportRoots();
            List<string> reportDirs = new List<string>();

            if (IsCustomReportsDir())
            {
                reportDirs.Add(GetReportsDir(GetDestination()));
            }
            else
            {
                foreach (string root in roots) reportDirs.Add(Path.Combine(root, "_Отчёты"));
            }

            foreach (string dir in reportDirs)
            {
                try
                {
                    if (!Directory.Exists(dir)) continue;
                    files.AddRange(Directory.GetFiles(dir, "*.html"));
                    files.AddRange(Directory.GetFiles(dir, "*.csv"));
                }
                catch { }
            }
            foreach (string root in roots)
            {
                try
                {
                    if (!Directory.Exists(root)) continue;
                    files.AddRange(Directory.GetFiles(root, "_Отчёт_*.html"));
                    files.AddRange(Directory.GetFiles(root, "_Журнал_*.csv"));
                }
                catch { }
            }

            List<string> unique = files.Distinct(StringComparer.OrdinalIgnoreCase)
                                       .OrderByDescending(delegate (string f) { return File.GetLastWriteTime(f); })
                                       .Take(500).ToList();

            _lvReports.BeginUpdate();
            _lvReports.Items.Clear();
            foreach (string f in unique)
            {
                FileInfo fi = new FileInfo(f);
                ListViewItem item = new ListViewItem(fi.LastWriteTime.ToString("dd.MM.yyyy HH:mm", CultureInfo.InvariantCulture));
                item.SubItems.Add(f.EndsWith(".html", StringComparison.OrdinalIgnoreCase) ? "Отчёт" : "Журнал");
                item.SubItems.Add(fi.Name);
                item.Tag = f;
                item.ToolTipText = f;
                _lvReports.Items.Add(item);
            }
            _lvReports.EndUpdate();

            string shownDir = reportDirs.Count > 0 ? reportDirs[0] : "";
            _lblReportsHint.Text = unique.Count == 0
                ? "Отчётов пока нет — они появятся в " + (shownDir.Length > 0 ? shownDir : "папке отчётов")
                : "Найдено файлов: " + unique.Count + " · " + shownDir;
        }

        bool IsCustomReportsDir()
        {
            return _chkReportsAuto != null && !_chkReportsAuto.Checked
                   && _txtReportsDir != null && _txtReportsDir.Text.Trim().Length > 0;
        }

        string GetReportsDir(string basePath)
        {
            if (IsCustomReportsDir()) return _txtReportsDir.Text.Trim().Trim('"');
            if (string.IsNullOrEmpty(basePath)) return "";
            return Path.Combine(basePath, "_Отчёты");
        }

        void UpdateReportsPathDisplay()
        {
            if (_chkReportsAuto == null || _txtReportsDir == null || _btnReportsBrowse == null) return;
            bool auto = _chkReportsAuto.Checked;
            _txtReportsDir.ReadOnly = auto;
            _btnReportsBrowse.Enabled = !auto;
            _txtReportsDir.BackColor = auto ? Color.FromArgb(245, 245, 245) : Color.White;
            if (auto) _txtReportsDir.Text = GetReportsDir(GetDestination());
        }

        void PickReportsDir()
        {
            using (FolderBrowserDialog dlg = new FolderBrowserDialog())
            {
                dlg.Description = "Куда складывать отчёты и журналы";
                dlg.ShowNewFolderButton = true;
                string cur = _txtReportsDir.Text.Trim();
                if (cur.Length > 0 && Directory.Exists(cur)) dlg.SelectedPath = cur;
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                _chkReportsAuto.Checked = false;
                _txtReportsDir.Text = dlg.SelectedPath;
                RefreshReports();
            }
        }

        List<string> GetReportRoots()
        {
            List<string> roots = new List<string>();
            string a = GetDestination();
            if (a.Length == 0) a = _lastDestination;
            if (a.Length > 0) roots.Add(a);
            if (_txtEmptyPath != null)
            {
                string b = _txtEmptyPath.Text.Trim();
                bool exists = roots.Exists(delegate (string r) { return string.Equals(r, b, StringComparison.OrdinalIgnoreCase); });
                if (b.Length > 0 && !exists) roots.Add(b);
            }
            if (_txtShotPath != null)
            {
                string c = _txtShotPath.Text.Trim();
                bool exists = roots.Exists(delegate (string r) { return string.Equals(r, c, StringComparison.OrdinalIgnoreCase); });
                if (c.Length > 0 && !exists) roots.Add(c);
            }
            return roots;
        }

        void PreviewSelected()
        {
            if (_lvReports.SelectedItems.Count == 0) return;
            _previewPath = _lvReports.SelectedItems[0].Tag as string;
            RenderPreview();
        }

        void RenderPreview()
        {
            if (_webPreview == null || string.IsNullOrEmpty(_previewPath)) return;
            if (_tabs.SelectedTab != _tabReports) return;   // отрисуем, когда вкладка станет видимой

            string path = _previewPath;
            if (!File.Exists(path))
            {
                _lblReportsHint.Text = "Файл не найден: " + path;
                return;
            }
            try
            {
                if (path.EndsWith(".html", StringComparison.OrdinalIgnoreCase))
                {
                    _webPreview.Navigate(new Uri(path));
                }
                else
                {
                    string html = BuildCsvHtml(path);
                    bool done = false;
                    try
                    {
                        string tempFile = Path.Combine(Path.GetTempPath(), "PhotoSorter_preview.html");
                        File.WriteAllText(tempFile, html, new UTF8Encoding(true));
                        _webPreview.Navigate(new Uri(tempFile));
                        done = true;
                    }
                    catch { }
                    if (!done) _webPreview.DocumentText = html;
                }
            }
            catch (Exception ex)
            {
                _lblReportsHint.Text = "Не удалось показать: " + ex.Message;
            }
        }

        string BuildCsvHtml(string path)
        {
            List<string[]> rows = RollbackEngine.ReadCsv(path);
            StringBuilder sb = new StringBuilder();
            sb.Append("<!DOCTYPE html><html><head><meta charset=\"utf-8\">");
            sb.Append("<meta http-equiv=\"X-UA-Compatible\" content=\"IE=edge\">");
            sb.Append("<style>body{font-family:'Segoe UI',Arial;margin:14px;color:#1f2328;background:#fff}");
            sb.Append("table{border-collapse:collapse;font-size:12px}th,td{border:1px solid #e1e4e8;padding:4px 7px;text-align:left;vertical-align:top}");
            sb.Append("th{background:#f6f8fa;position:sticky;top:0}code{font-family:Consolas,monospace;font-size:11px}");
            sb.Append(".muted{color:#6a737d;font-size:12px}</style></head><body>");
            sb.Append("<p class=\"muted\">Журнал: <code>").Append(System.Net.WebUtility.HtmlEncode(path)).Append("</code></p>");
            sb.Append("<p class=\"muted\">Строк: ").Append(Math.Max(0, rows.Count - 1)).Append("</p><table>");
            int limit = Math.Min(rows.Count, 601);
            for (int i = 0; i < limit; i++)
            {
                sb.Append("<tr>");
                foreach (string cell in rows[i])
                {
                    string text = System.Net.WebUtility.HtmlEncode(cell ?? "");
                    sb.Append(i == 0 ? "<th>" + text + "</th>" : "<td>" + text + "</td>");
                }
                sb.Append("</tr>");
            }
            sb.Append("</table>");
            if (rows.Count > limit) sb.Append("<p class=\"muted\">Показаны первые ").Append(limit).Append(" строк.</p>");
            sb.Append("</body></html>");
            return sb.ToString();
        }

        void SelectReport(string path)
        {
            if (string.IsNullOrEmpty(path) || _lvReports == null) return;
            foreach (ListViewItem item in _lvReports.Items)
            {
                string tag = item.Tag as string;
                if (string.Equals(tag, path, StringComparison.OrdinalIgnoreCase))
                {
                    item.Selected = true;
                    item.Focused = true;
                    item.EnsureVisible();
                    return;
                }
            }
        }

        void OpenSelectedReport()
        {
            if (_lvReports.SelectedItems.Count == 0) return;
            string path = _lvReports.SelectedItems[0].Tag as string;
            OpenPath(path);
        }

        async void BtnRollback_Click(object sender, EventArgs e)
        {
            if (_busy) return;
            if (_lvReports.SelectedItems.Count == 0)
            {
                MessageBox.Show(this, "Сначала выберите в списке журнал (.csv), по которому нужно вернуть файлы.",
                    "Отмена сортировки", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            string path = _lvReports.SelectedItems[0].Tag as string;
            if (path == null || !path.EndsWith(".csv", StringComparison.OrdinalIgnoreCase))
            {
                MessageBox.Show(this, "Выбран отчёт, а не журнал. Для отмены нужен файл журнала (.csv).",
                    "Отмена сортировки", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            if (MessageBox.Show(this, "Вернуть файлы на исходные места по журналу?\n\n" + Path.GetFileName(path),
                    "Отмена сортировки", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                return;

            SetBusy(true);
            try
            {
                string journal = path;
                RollbackResult res = await Task.Run(() => RollbackEngine.Run(journal, new Progress<ProgressInfo>(OnStatusProgress)));
                _statusText.Text = "Отмена сортировки: возвращено " + res.Restored + ", ошибок " + res.Errors;
                string text = "Возвращено файлов: " + res.Restored + "\nУдалено копий: " + res.Deleted +
                              "\nПропущено: " + res.Skipped + "\nОшибок: " + res.Errors;
                if (res.Messages.Count > 0)
                    text += "\n\n" + string.Join(Environment.NewLine, res.Messages.Take(10).ToArray());
                MessageBox.Show(this, text, "Отмена сортировки", MessageBoxButtons.OK, MessageBoxIcon.Information);
                RefreshReports();
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "Ошибка отмены", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                SetBusy(false);
            }
        }

        void OpenPath(string path)
        {            if (string.IsNullOrEmpty(path)) return;
            try
            {
                if (Directory.Exists(path))
                {
                    System.Diagnostics.Process.Start("explorer.exe", "\"" + path + "\"");
                }
                else if (File.Exists(path))
                {
                    System.Diagnostics.Process.Start(path);
                }
                else
                {
                    MessageBox.Show(this, "Не найдено: " + path, "Нет пути", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "Не удалось открыть", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        // ================================================================
        //  Пустые папки
        // ================================================================

        async void BtnScan_Click(object sender, EventArgs e)
        {
            if (_busy) return;
            string path = _txtEmptyPath.Text.Trim();
            if (path.Length == 0 || !Directory.Exists(path))
            {
                MessageBox.Show(this, "Укажите существующую папку.", "Нет папки", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            SetBusy(true);
            _emptyStart = DateTime.Now;
            _emptyProgress.Style = ProgressBarStyle.Continuous;
            _emptyProgress.Value = 0;
            _lblEmptyProgress.Text = "0%";
            _lbEmpty.Items.Clear();
            _btnDelete.Enabled = false;
            _lblEmptyCount.Text = "Поиск пустых папок...";
            try
            {
                EmptyEngine engine = new EmptyEngine();
                EmptyScanResult res = await Task.Run(() => engine.Scan(path, new Progress<ProgressInfo>(OnEmptyProgress)));
                foreach (string p in res.Empty) _lbEmpty.Items.Add(p);
                _lblEmptyCount.Text = res.Empty.Count == 0
                    ? "Пустых папок не найдено (просмотрено " + res.Scanned + ")"
                    : "Найдено пустых папок: " + res.Empty.Count + " (просмотрено " + res.Scanned + ")";
                _btnDelete.Enabled = res.Empty.Count > 0;
                _statusText.Text = _lblEmptyCount.Text;
            }
            catch (Exception ex)
            {
                _lblEmptyCount.Text = "Ошибка: " + ex.Message;
                MessageBox.Show(this, ex.Message, "Ошибка поиска", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                SetBusy(false);
            }
        }

        async void BtnDelete_Click(object sender, EventArgs e)
        {
            if (_busy) return;
            string path = _txtEmptyPath.Text.Trim();
            if (path.Length == 0 || !Directory.Exists(path)) return;

            int count = _lbEmpty.Items.Count;
            if (count == 0) return;
            if (MessageBox.Show(this, "Удалить пустые папки (" + count + ")?\n\nУдаляются только пустые папки, файлы не затрагиваются.",
                    "Удаление пустых папок", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                return;

            SetBusy(true);
            _emptyStart = DateTime.Now;
            _emptyProgress.Style = ProgressBarStyle.Continuous;
            _emptyProgress.Value = 0;
            _lblEmptyProgress.Text = "0%";
            _lblEmptyCount.Text = "Поиск пустых папок...";
            _emptyEngine = new EmptyEngine();
            try
            {
                EmptyDeleteResult res = await Task.Run(() => _emptyEngine.Delete(path, new Progress<ProgressInfo>(OnEmptyProgress)));
                _lastEmptyResult = res;

                string stamp = DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss", CultureInfo.InvariantCulture);
                string reportsDir = GetReportsDir(path);
                string journal = Path.Combine(reportsDir, "Пустые_папки_" + stamp + ".csv");
                string report = Path.Combine(reportsDir, "Пустые_папки_" + stamp + ".html");
                res.JournalPath = journal;
                try
                {
                    ReportWriter.WriteEmptyJournal(res, journal);
                    ReportWriter.WriteEmptyReport(res, report);
                    res.ReportPath = report;
                    _lastEmptyReport = report;
                    _btnEmptyReport.Enabled = true;
                }
                catch (Exception ex)
                {
                    AppendLog("Не удалось сохранить отчёт: " + ex.Message, true);
                }

                _lbEmpty.Items.Clear();
                foreach (string p in res.StillEmpty) _lbEmpty.Items.Add(p);
                _lblEmptyCount.Text = string.Format(CultureInfo.InvariantCulture,
                    "Удалено папок: {0}; ошибок: {1}; пустых осталось: {2}", res.Removed.Count, res.Errors.Count, res.StillEmpty.Count);
                _btnDelete.Enabled = res.StillEmpty.Count > 0;
                _statusText.Text = _lblEmptyCount.Text;

                string text = "Удалено пустых папок: " + res.Removed.Count;
                if (res.Errors.Count > 0) text += "\nОшибок: " + res.Errors.Count;
                text += "\n\nПроверка: удалённые папки на диске — " + (res.NotDeleted.Count == 0 ? "нет" : res.NotDeleted.Count + " шт.");
                text += "\nПроверка: пустых осталось — " + res.StillEmpty.Count;
                MessageBox.Show(this, text, "Готово", MessageBoxButtons.OK, MessageBoxIcon.Information);
                RefreshReports();
                SelectReport(report);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "Ошибка удаления", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                SetBusy(false);
            }
        }

        // ================================================================
        //  Скриншоты
        // ================================================================

        void UpdateShotDestFromSource()
        {
            if (_txtShotDest == null || _txtShotPath == null) return;
            string src = _txtShotPath.Text.Trim();
            _txtShotDest.Text = src.Length == 0 ? "" : Path.Combine(src, "_Скриншоты");
        }

        void ShotNearChanged(object sender, EventArgs e)
        {
            if (_chkShotNear == null || _txtShotDest == null) return;
            bool near = _chkShotNear.Checked;
            _txtShotDest.Enabled = !near;
            if (_btnShotDestBrowse != null) _btnShotDestBrowse.Enabled = !near;
            if (near) UpdateShotDestFromSource();
        }

        string GetShotDest()
        {
            if (_chkShotNear != null && _chkShotNear.Checked)
            {
                string src = _txtShotPath.Text.Trim();
                return src.Length == 0 ? "" : Path.Combine(src, "_Скриншоты");
            }
            return _txtShotDest == null ? "" : _txtShotDest.Text.Trim();
        }

        void PickShotDest()
        {
            using (FolderBrowserDialog dlg = new FolderBrowserDialog())
            {
                dlg.Description = "Куда складывать скриншоты";
                dlg.ShowNewFolderButton = true;
                string cur = _txtShotDest.Text.Trim();
                if (cur.Length > 0 && Directory.Exists(cur)) dlg.SelectedPath = cur;
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                _chkShotNear.Checked = false;
                _txtShotDest.Text = dlg.SelectedPath;
            }
        }

        async void BtnShotScan_Click(object sender, EventArgs e)
        {
            if (_busy) return;
            string path = _txtShotPath.Text.Trim();
            if (path.Length == 0 || !Directory.Exists(path))
            {
                MessageBox.Show(this, "Укажите существующую папку.", "Нет папки", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            string dest = GetShotDest();
            if (dest.Length > 0 && string.Equals(path.TrimEnd('\\'), dest.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
            {
                MessageBox.Show(this, "Папка «Куда» совпадает с «Откуда». Укажите другую.", "Проверьте пути", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            SetBusy(true);
            _shotStart = DateTime.Now;
            _shotProgress.Style = ProgressBarStyle.Continuous;
            _shotProgress.Value = 0;
            _lblShotProgress.Text = "0%";
            _clbShots.Items.Clear();
            _shotItems = new List<ScreenshotItem>();
            _btnShotMove.Enabled = false;
            _lblShotCount.Text = "Поиск скриншотов...";
            try
            {
                ScreenshotEngine engine = new ScreenshotEngine();
                _shotEngine = engine;
                ScreenshotScanResult res = await Task.Run(() => engine.Scan(path, dest, new Progress<ProgressInfo>(OnShotProgress)));
                _shotItems = res.Found;
                foreach (ScreenshotItem it in res.Found)
                    _clbShots.Items.Add(it.Name + "  —  " + it.Reason, true);
                _btnShotMove.Enabled = res.Found.Count > 0;
                _lblShotCount.Text = res.Found.Count == 0
                    ? "Скриншотов не найдено (проверено изображений: " + res.Scanned + ")"
                    : "Найдено: " + res.Found.Count + " из " + res.Scanned + " изображений. Снимите галочки с лишних.";
                _statusText.Text = _lblShotCount.Text;
            }
            catch (Exception ex)
            {
                _lblShotCount.Text = "Ошибка: " + ex.Message;
                MessageBox.Show(this, ex.Message, "Ошибка поиска", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                SetBusy(false);
            }
        }

        async void BtnShotMove_Click(object sender, EventArgs e)
        {
            if (_busy) return;
            string path = _txtShotPath.Text.Trim();
            if (path.Length == 0 || !Directory.Exists(path)) return;

            List<ScreenshotItem> chosen = new List<ScreenshotItem>();
            for (int i = 0; i < _clbShots.Items.Count; i++)
            {
                if (_clbShots.GetItemChecked(i) && i < _shotItems.Count) chosen.Add(_shotItems[i]);
            }
            if (chosen.Count == 0)
            {
                MessageBox.Show(this, "Отметьте галочками скриншоты, которые нужно перенести.", "Скриншоты", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            string dest = GetShotDest();
            if (dest.Length == 0)
            {
                MessageBox.Show(this, "Укажите папку, куда складывать скриншоты.", "Нет папки", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            bool copy = _chkShotCopy.Checked;
            bool byMonth = _chkShotByMonth.Checked;
            string verb = copy ? "Скопировать" : "Перенести";
            if (MessageBox.Show(this, verb + " скриншоты (" + chosen.Count + " шт.) в папку:\n" + dest + "?",
                    "Скриншоты", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                return;

            SetBusy(true);
            _shotStart = DateTime.Now;
            _shotProgress.Style = ProgressBarStyle.Continuous;
            _shotProgress.Value = 0;
            _lblShotProgress.Text = "0%";
            _lblShotCount.Text = "Перенос скриншотов...";
            try
            {
                ScreenshotEngine engine = new ScreenshotEngine();
                _shotEngine = engine;
                ScreenshotMoveResult res = await Task.Run(() => engine.Move(chosen, path, dest, copy, byMonth, new Progress<ProgressInfo>(OnShotProgress)));

                string reportsDir = GetReportsDir(path);
                string stamp = DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss", CultureInfo.InvariantCulture);
                string journal = Path.Combine(reportsDir, "Скриншоты_" + stamp + ".csv");
                string report = Path.Combine(reportsDir, "Скриншоты_" + stamp + ".html");
                res.JournalPath = journal;
                try
                {
                    PathUtil.EnsureDir(reportsDir);
                    ReportWriter.WriteShotsJournal(res, journal);
                    ReportWriter.WriteShotsReport(res, report);
                    res.ReportPath = report;
                    _lastShotReport = report;
                    _btnShotOpenReport.Enabled = true;
                }
                catch (Exception ex)
                {
                    AppendLog("Не удалось сохранить отчёт по скриншотам: " + ex.Message, true);
                }

                _clbShots.Items.Clear();
                _shotItems = new List<ScreenshotItem>();
                _btnShotMove.Enabled = false;
                _lblShotCount.Text = (copy ? "Скопировано: " : "Перенесено: ") + res.Moved + "; ошибок: " + res.Errors;
                _statusText.Text = _lblShotCount.Text;

                string text = (copy ? "Скопировано" : "Перенесено") + " скриншотов: " + res.Moved;
                if (res.Errors > 0) text += "\nОшибок: " + res.Errors;
                text += "\n\nПапка: " + dest;
                MessageBox.Show(this, text, "Готово", MessageBoxButtons.OK, MessageBoxIcon.Information);

                RefreshReports();
                SelectReport(report);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "Ошибка", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                SetBusy(false);
            }
        }

        // ================================================================
        //  Настройки
        // ================================================================

        string SettingsPath
        {
            get
            {
                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "PhotoSorter");
                return Path.Combine(dir, "settings.ini");
            }
        }

        void LoadSettings()
        {
            try
            {
                if (!File.Exists(SettingsPath)) return;
                Dictionary<string, string> map = new Dictionary<string, string>();
                foreach (string line in File.ReadAllLines(SettingsPath))
                {
                    int idx = line.IndexOf('=');
                    if (idx <= 0) continue;
                    map[line.Substring(0, idx).Trim()] = line.Substring(idx + 1).Trim();
                }
                string v;
                if (map.TryGetValue("near", out v)) _chkNear.Checked = v == "1";
                if (map.TryGetValue("source", out v) && _txtSource.Text.Length == 0) _txtSource.Text = v;
                if (map.TryGetValue("dest", out v) && !_chkNear.Checked) _txtDest.Text = v;
                if (map.TryGetValue("emptyPath", out v) && _txtEmptyPath != null) _txtEmptyPath.Text = v;
                if (map.TryGetValue("reportsAuto", out v)) _chkReportsAuto.Checked = v == "1";
                if (map.TryGetValue("reportsDir", out v) && v.Length > 0)
                {
                    _chkReportsAuto.Checked = false;
                    _txtReportsDir.Text = v;
                }
                if (map.TryGetValue("copy", out v)) { bool c = v == "1"; _rbCopy.Checked = c; _rbMove.Checked = !c; }
                if (map.TryGetValue("rename", out v)) _chkRename.Checked = v == "1";
                if (map.TryGetValue("nameMask", out v) && v.Length > 0) _cmbMask.Text = v;
                if (map.TryGetValue("raw", out v)) _chkRaw.Checked = v == "1";
                if (map.TryGetValue("video", out v)) _chkVideo.Checked = v == "1";
                if (map.TryGetValue("nodate", out v)) _chkNoDate.Checked = v == "1";
                if (map.TryGetValue("shotsInSort", out v)) _chkShotsSeparate.Checked = v == "1";
                if (map.TryGetValue("shotNear", out v)) _chkShotNear.Checked = v == "1";
                if (map.TryGetValue("shotPath", out v) && v.Length > 0) _txtShotPath.Text = v;
                if (map.TryGetValue("shotDest", out v) && v.Length > 0)
                {
                    _chkShotNear.Checked = false;
                    _txtShotDest.Text = v;
                }
                if (map.TryGetValue("shotCopy", out v)) _chkShotCopy.Checked = v == "1";
                if (map.TryGetValue("shotByMonth", out v)) _chkShotByMonth.Checked = v == "1";
            }
            catch { }
        }

        void SaveSettings()
        {
            try
            {
                string dir = Path.GetDirectoryName(SettingsPath);
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                List<string> lines = new List<string>();
                lines.Add("source=" + _txtSource.Text.Trim());
                lines.Add("dest=" + _txtDest.Text.Trim());
                lines.Add("emptyPath=" + (_txtEmptyPath == null ? "" : _txtEmptyPath.Text.Trim()));
                lines.Add("reportsAuto=" + (_chkReportsAuto.Checked ? "1" : "0"));
                lines.Add("reportsDir=" + (_chkReportsAuto.Checked ? "" : _txtReportsDir.Text.Trim()));
                lines.Add("near=" + (_chkNear.Checked ? "1" : "0"));
                lines.Add("copy=" + (_rbCopy.Checked ? "1" : "0"));
                lines.Add("rename=" + (_chkRename.Checked ? "1" : "0"));
                lines.Add("nameMask=" + _cmbMask.Text.Trim());
                lines.Add("raw=" + (_chkRaw.Checked ? "1" : "0"));
                lines.Add("video=" + (_chkVideo.Checked ? "1" : "0"));
                lines.Add("nodate=" + (_chkNoDate.Checked ? "1" : "0"));
                lines.Add("shotsInSort=" + (_chkShotsSeparate.Checked ? "1" : "0"));
                lines.Add("shotPath=" + _txtShotPath.Text.Trim());
                lines.Add("shotDest=" + (_chkShotNear.Checked ? "" : _txtShotDest.Text.Trim()));
                lines.Add("shotNear=" + (_chkShotNear.Checked ? "1" : "0"));
                lines.Add("shotCopy=" + (_chkShotCopy.Checked ? "1" : "0"));
                lines.Add("shotByMonth=" + (_chkShotByMonth.Checked ? "1" : "0"));
                File.WriteAllLines(SettingsPath, lines.ToArray());
            }
            catch { }
        }

        void MainForm_FormClosing(object sender, FormClosingEventArgs e)
        {
            if (_busy)
            {
                if (MessageBox.Show(this, "Идёт обработка. Прервать и закрыть?", "Закрыть приложение",
                        MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                {
                    e.Cancel = true;
                    return;
                }
                if (_engine != null) _engine.CancelRequested = true;
                if (_emptyEngine != null) _emptyEngine.CancelRequested = true;
                if (_shotEngine != null) _shotEngine.CancelRequested = true;
            }
            SaveSettings();
        }
    }
}
