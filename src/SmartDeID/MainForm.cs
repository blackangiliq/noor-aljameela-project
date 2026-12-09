using System.Drawing;
using System.Drawing.Imaging;

namespace SmartDeID;

/// <summary>
/// الواجهة الرسومية: نافذة واحدة فيها تبويبان
///   ① إلغاء الهوية       : فتح صورة ← اكتشاف ← إخفاء ← حفظ
///   ② الاختبار والتقييم  : حساب Accuracy و Precision و Recall و F1-Score
/// </summary>
public class MainForm : Form
{
    // ============ عناصر التبويب الأول ============
    private readonly Button btnOpen = MakeButton("فتح صورة");
    private readonly Button btnRun = MakeButton("إلغاء الهوية", accent: true);
    private readonly Button btnSave = MakeButton("حفظ النتيجة");
    private readonly Button btnFolder = MakeButton("معالجة مجلد كامل");
    private readonly CheckBox chkFaces = MakeCheck("الوجوه", true);
    private readonly CheckBox chkPlates = MakeCheck("لوحات السيارات", true);
    private readonly CheckBox chkNumbers = MakeCheck("الأرقام الحساسة", true);
    private readonly CheckBox chkPersons = MakeCheck("الأشخاص بالكامل", false);
    private readonly ComboBox cmbMethod = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 170 };
    private readonly NumericUpDown numConfidence = new()
    { Minimum = 0.05M, Maximum = 0.95M, Increment = 0.05M, DecimalPlaces = 2, Value = 0.35M, Width = 70 };
    private readonly PictureBox picOriginal = MakePicture();
    private readonly PictureBox picResult = MakePicture();
    private readonly TextBox txtLog = MakeLog();

    // ============ عناصر التبويب الثاني ============
    private readonly Button btnEvaluate = MakeButton("تشغيل التقييم", accent: true);
    private readonly DataGridView grid = new()
    {
        Dock = DockStyle.Top, Height = 175, ReadOnly = true, AllowUserToAddRows = false,
        RowHeadersVisible = false, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
        BackgroundColor = Color.White, SelectionMode = DataGridViewSelectionMode.FullRowSelect
    };
    private readonly PictureBox picChart = MakePicture();
    private readonly TextBox txtEvalLog = MakeLog();

    // ============ شريط الحالة ============
    private readonly TabControl tabs = new() { Dock = DockStyle.Fill, RightToLeftLayout = true };
    private readonly ToolStripStatusLabel lblStatus = new() { Spring = true, TextAlign = ContentAlignment.MiddleRight };
    private readonly ToolStripProgressBar progressBar = new() { Visible = false, Width = 220 };

    // ============ البيانات ============
    public AnonymizationPipeline Pipeline { get; private set; }
    public PipelineResult LastResult { get; private set; }
    public List<EvalResult> LastEvaluation { get; private set; }
    private Bitmap currentImage;
    private string currentPath;

    public MainForm()
    {
        Text = "SmartDeID — نظام ذكي لإلغاء الهوية وحماية الخصوصية في الصور  |  AI-Based Image De-identification (Digital Covers)";
        RightToLeft = RightToLeft.Yes;
        RightToLeftLayout = true;
        Font = new Font("Segoe UI", 10f);
        Size = new Size(1400, 860);
        MinimumSize = new Size(1100, 700);
        StartPosition = FormStartPosition.CenterScreen;

        cmbMethod.Items.AddRange(new object[] { "تمويه (Blur)", "بكسلة (Pixelate)", "مربع أسود (Black box)" });
        cmbMethod.SelectedIndex = 0;

        tabs.TabPages.Add(BuildAnonymizeTab());
        tabs.TabPages.Add(BuildEvaluateTab());
        var status = new StatusStrip { RightToLeft = RightToLeft.Yes };
        status.Items.AddRange(new ToolStripItem[] { lblStatus, progressBar });
        Controls.Add(tabs);
        Controls.Add(status);

        btnOpen.Click += async (_, _) => await OpenImageAsync();
        btnRun.Click += async (_, _) => await RunAsync();
        btnSave.Click += (_, _) => SaveResult();
        btnFolder.Click += async (_, _) => await ProcessFolderAsync();
        btnEvaluate.Click += async (_, _) => await RunEvaluationAsync();
        Shown += async (_, _) => { if (Pipeline == null) await LoadModelsAsync(); };
    }

    // ------------------------------------------------------------------
    // بناء الواجهة
    // ------------------------------------------------------------------
    private TabPage BuildAnonymizeTab()
    {
        var page = new TabPage("① إلغاء الهوية") { Padding = new Padding(6) };

        var toolbar = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(2, 2, 2, 6) };
        toolbar.Controls.AddRange(new Control[]
        {
            btnOpen, btnRun, btnSave, btnFolder, Separator(),
            MakeLabel("ماذا نخفي؟"), chkFaces, chkPlates, chkNumbers, chkPersons, Separator(),
            MakeLabel("طريقة الإخفاء:"), cmbMethod, MakeLabel("حد الثقة:"), numConfidence
        });

        var images = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 2 };
        images.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        images.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        images.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        images.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        images.Controls.Add(MakeTitle("الصورة الأصلية + كل ما تعرّف عليه الذكاء الاصطناعي"), 0, 0);
        images.Controls.Add(MakeTitle("الصورة بعد إلغاء الهوية (آمنة للنشر)"), 1, 0);
        images.Controls.Add(picOriginal, 0, 1);
        images.Controls.Add(picResult, 1, 1);

        txtLog.Dock = DockStyle.Bottom;
        txtLog.Height = 150;

        page.Controls.Add(images);     // Fill أولاً
        page.Controls.Add(txtLog);     // ثم الأسفل
        page.Controls.Add(toolbar);    // ثم الأعلى
        return page;
    }

    private TabPage BuildEvaluateTab()
    {
        var page = new TabPage("② الاختبار والتقييم") { Padding = new Padding(6) };

        var top = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(2, 2, 2, 6) };
        top.Controls.Add(btnEvaluate);
        top.Controls.Add(MakeLabel("يشغّل النماذج على صور اختبار نعرف إجابتها الصحيحة (مجلد testdata) " +
                                   "ثم يحسب Accuracy و Precision و Recall و F1-Score"));

        foreach (var name in new[] { "الفئة", "الصور", "TP", "FP", "FN", "Accuracy", "Precision", "Recall", "F1-Score" })
            grid.Columns.Add(name, name);
        grid.Columns[0].FillWeight = 220;

        var bottom = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2 };
        bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 62));
        bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 38));
        txtEvalLog.Dock = DockStyle.Fill;
        bottom.Controls.Add(picChart, 0, 0);
        bottom.Controls.Add(txtEvalLog, 1, 0);

        page.Controls.Add(bottom);
        page.Controls.Add(grid);
        page.Controls.Add(top);
        return page;
    }

    // ------------------------------------------------------------------
    // تحميل النماذج (مرة واحدة عند فتح البرنامج)
    // ------------------------------------------------------------------
    public async Task LoadModelsAsync()
    {
        SetBusy(true, "جاري تجهيز نماذج الذكاء الاصطناعي ...");
        try
        {
            if (!ModelDownloader.AllModelsExist())
            {
                progressBar.Visible = true;
                var progress = new Progress<(string File, int Percent)>(p =>
                {
                    lblStatus.Text = $"تحميل النموذج لأول مرة: {p.File}  {p.Percent}%";
                    progressBar.Value = p.Percent;
                });
                await ModelDownloader.DownloadMissingAsync(progress);
                progressBar.Visible = false;
            }
            Pipeline = await Task.Run(() => new AnonymizationPipeline());
            SetBusy(false, "جاهز ✓   النماذج: YOLO26x (80 فئة) + YOLO26m-face + YOLO11x-plate + Tesseract OCR");
        }
        catch (Exception ex)
        {
            SetBusy(false, "خطأ في تحميل النماذج");
            MessageBox.Show(this, "تعذر تحميل النماذج:\n" + ex.Message, "خطأ", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    // ------------------------------------------------------------------
    // التبويب الأول: إلغاء الهوية
    // ------------------------------------------------------------------
    public async Task OpenImageAsync(string path = null)
    {
        if (path == null)
        {
            using var dialog = new OpenFileDialog
            {
                Filter = "الصور|*.jpg;*.jpeg;*.png;*.bmp;*.webp",
                InitialDirectory = Directory.Exists(AppPaths.Samples) ? AppPaths.Samples : ""
            };
            if (dialog.ShowDialog(this) != DialogResult.OK) return;
            path = dialog.FileName;
        }

        currentImage?.Dispose();
        currentImage = ImageHelper.Load(path);
        currentPath = path;
        picOriginal.Image = currentImage;
        picResult.Image = null;
        await RunAsync();   // نبدأ مباشرة بعد فتح الصورة
    }

    private PipelineOptions ReadOptions() => new()
    {
        HideFaces = chkFaces.Checked,
        HidePlates = chkPlates.Checked,
        HideNumbers = chkNumbers.Checked,
        HidePersons = chkPersons.Checked,
        Method = (HideMethod)cmbMethod.SelectedIndex,
        Confidence = (float)numConfidence.Value
    };

    public async Task RunAsync()
    {
        if (Pipeline == null || currentImage == null) return;
        SetBusy(true, "جاري التحليل والإخفاء ...");

        var options = ReadOptions();
        var image = currentImage;
        var result = await Task.Run(() => Pipeline.Run(image, options));

        LastResult = result;
        picOriginal.Image = result.Preview;
        picResult.Image = result.Output;
        txtLog.Text = Summarize(Path.GetFileName(currentPath), result);
        SetBusy(false, $"تم ✓  أُخفيت {result.Sensitive.Count} معلومة حساسة خلال {result.Time.TotalSeconds:0.00} ثانية");
    }

    private static string Summarize(string file, PipelineResult r)
    {
        string Count(IEnumerable<Detection> list) => list.Any()
            ? string.Join("،  ", list.GroupBy(d => d.Label).OrderByDescending(g => g.Count()).Select(g => $"{g.Key} × {g.Count()}"))
            : "لا شيء";

        var lines = new List<string>
        {
            $"الملف: \u200E{file}\u200E        الزمن: {r.Time.TotalSeconds:0.00} ثانية",
            $"تعرّف YOLO26x على {r.Objects.Count} جسم:  {Count(r.Objects)}",
            $"المعلومات الحساسة التي تم إخفاؤها ({r.Sensitive.Count}):  {Count(r.Sensitive)}"
        };
        lines.AddRange(r.Sensitive.Select(d =>
            $"    • {d.Label,-14} ثقة {d.Confidence:P0}   بواسطة {d.Source}   المكان ({d.Box.X:0},{d.Box.Y:0}) الحجم {d.Box.Width:0}×{d.Box.Height:0}"));
        return string.Join(Environment.NewLine, lines);
    }

    private void SaveResult()
    {
        if (LastResult == null) return;
        using var dialog = new SaveFileDialog
        {
            Filter = "JPEG|*.jpg|PNG|*.png",
            FileName = Path.GetFileNameWithoutExtension(currentPath) + "_anonymized.jpg"
        };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        LastResult.Output.Save(dialog.FileName,
            dialog.FileName.EndsWith(".png", StringComparison.OrdinalIgnoreCase) ? ImageFormat.Png : ImageFormat.Jpeg);
        lblStatus.Text = "تم الحفظ: " + dialog.FileName;
    }

    /// <summary>يعالج كل الصور داخل مجلد (مثلاً صور كاميرا في مكان عام) ويحفظها في مجلد anonymized.</summary>
    private async Task ProcessFolderAsync()
    {
        if (Pipeline == null) return;
        using var dialog = new FolderBrowserDialog { Description = "اختر مجلد الصور" };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;

        var files = Directory.GetFiles(dialog.SelectedPath)
            .Where(f => new[] { ".jpg", ".jpeg", ".png", ".bmp" }.Contains(Path.GetExtension(f).ToLowerInvariant()))
            .ToList();
        string outFolder = Path.Combine(dialog.SelectedPath, "anonymized");
        Directory.CreateDirectory(outFolder);

        SetBusy(true, "جاري معالجة المجلد ...");
        progressBar.Visible = true;
        var options = ReadOptions();
        int total = 0;
        for (int i = 0; i < files.Count; i++)
        {
            string file = files[i];
            int hidden = await Task.Run(() =>
            {
                using var img = ImageHelper.Load(file);
                var r = Pipeline.Run(img, options);
                r.Output.Save(Path.Combine(outFolder, Path.GetFileNameWithoutExtension(file) + ".jpg"), ImageFormat.Jpeg);
                r.Output.Dispose();
                r.Preview.Dispose();
                return r.Sensitive.Count;
            });
            total += hidden;
            progressBar.Value = (i + 1) * 100 / files.Count;
            txtLog.AppendText($"\u200E{Path.GetFileName(file)}\u200E: أُخفيت {hidden} معلومة{Environment.NewLine}");
        }
        progressBar.Visible = false;
        SetBusy(false, $"تمت معالجة {files.Count} صورة، وإخفاء {total} معلومة حساسة ← {outFolder}");
    }

    // ------------------------------------------------------------------
    // التبويب الثاني: الاختبار والتقييم
    // ------------------------------------------------------------------
    public async Task RunEvaluationAsync()
    {
        if (Pipeline == null) return;
        SetBusy(true, "جاري التقييم على صور الاختبار ...");
        txtEvalLog.Clear();
        grid.Rows.Clear();

        float conf = (float)numConfidence.Value;
        IProgress<string> log = new Progress<string>(line => txtEvalLog.AppendText(line + Environment.NewLine));

        var rows = await Task.Run(() => new List<EvalResult>
        {
            Evaluator.Evaluate("الوجوه (Faces)", Path.Combine(AppPaths.TestData, "faces"),
                img => Pipeline.DetectFaces(img, conf), log.Report),
            Evaluator.Evaluate("لوحات السيارات (Plates)", Path.Combine(AppPaths.TestData, "plates"),
                img => Pipeline.DetectPlates(img, conf), log.Report),
            Evaluator.Evaluate("الأرقام الحساسة (ID Numbers)", Path.Combine(AppPaths.TestData, "numbers"),
                img => Pipeline.DetectNumbers(img), log.Report),
        });
        rows.Add(Evaluator.Total(rows));
        LastEvaluation = rows;

        foreach (var r in rows)
            grid.Rows.Add(r.Category, r.Images, r.TP, r.FP, r.FN,
                Evaluator.P(r.Accuracy), Evaluator.P(r.Precision), Evaluator.P(r.Recall), Evaluator.P(r.F1));
        grid.Rows[^1].DefaultCellStyle.Font = new Font(Font, FontStyle.Bold);

        picChart.Image = ChartDrawer.DrawMetrics(rows);
        Evaluator.SaveReport(rows, conf, AppPaths.Results);
        SetBusy(false, "انتهى التقييم ✓  النتائج محفوظة في مجلد results");
    }

    public void ShowTab(int index) => tabs.SelectedIndex = index;

    // ------------------------------------------------------------------
    // أدوات صغيرة لبناء الواجهة
    // ------------------------------------------------------------------
    private void SetBusy(bool busy, string message)
    {
        foreach (var b in new[] { btnOpen, btnRun, btnSave, btnFolder, btnEvaluate }) b.Enabled = !busy;
        UseWaitCursor = busy;
        lblStatus.Text = message;
    }

    private static Button MakeButton(string text, bool accent = false)
    {
        var b = new Button { Text = text, AutoSize = true, Padding = new Padding(10, 4, 10, 4), Margin = new Padding(4) };
        if (accent)
        {
            b.BackColor = Color.FromArgb(37, 125, 224);
            b.ForeColor = Color.White;
            b.FlatStyle = FlatStyle.Flat;
            b.FlatAppearance.BorderSize = 0;
        }
        return b;
    }

    private static CheckBox MakeCheck(string text, bool on) =>
        new() { Text = text, Checked = on, AutoSize = true, Margin = new Padding(6, 10, 6, 4) };

    private static Label MakeLabel(string text) =>
        new() { Text = text, AutoSize = true, Margin = new Padding(8, 10, 2, 4) };

    private static Label MakeTitle(string text) =>
        new() { Text = text, AutoSize = true, Font = new Font("Segoe UI", 11f, FontStyle.Bold), Margin = new Padding(4, 4, 4, 2) };

    private static Label Separator() =>
        new() { AutoSize = false, Width = 2, Height = 30, BorderStyle = BorderStyle.Fixed3D, Margin = new Padding(8, 4, 8, 4) };

    private static PictureBox MakePicture() => new()
    {
        Dock = DockStyle.Fill, SizeMode = PictureBoxSizeMode.Zoom,
        BackColor = Color.FromArgb(240, 240, 240), BorderStyle = BorderStyle.FixedSingle, Margin = new Padding(4)
    };

    private static TextBox MakeLog() => new()
    {
        Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical,
        Font = new Font("Segoe UI", 9.5f), BackColor = Color.White, RightToLeft = RightToLeft.Yes
    };
}
