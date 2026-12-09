using System.Drawing;
using System.Drawing.Imaging;

namespace SmartDeID;

/// <summary>
/// أداة مساعدة لصنع صور التوثيق (README) تلقائياً — ليست جزءاً من فكرة المشروع.
///     SmartDeID.exe --make-docs
/// تحفظ: صور قبل/بعد لكل صورة في samples، لقطات من الواجهة، ونتائج التقييم.
/// </summary>
public static class DocsMaker
{
    public static void Run()
    {
        var form = new MainForm { StartPosition = FormStartPosition.Manual, Location = new Point(20, 20) };
        form.Shown += async (_, _) =>
        {
            await form.LoadModelsAsync();
            Directory.CreateDirectory(AppPaths.DocsImages);

            // 1) صور قبل / بعد لكل صورة في مجلد samples
            var samples = Directory.GetFiles(AppPaths.Samples, "*.jpg").OrderBy(f => f).ToList();
            foreach (var file in samples)
            {
                string name = Path.GetFileNameWithoutExtension(file);
                await Task.Run(() =>
                {
                    using var img = ImageHelper.Load(file);
                    var r = form.Pipeline.Run(img, new PipelineOptions());
                    Save(r.Preview, $"{name}_1_detected.jpg");
                    Save(r.Output, $"{name}_2_anonymized.jpg");
                    File.AppendAllText(Path.Combine(AppPaths.Results, "samples_log.txt"),
                        $"{name}: objects={r.Objects.Count} sensitive={r.Sensitive.Count} " +
                        $"[{string.Join(", ", r.Sensitive.Select(d => d.ToString()))}] time={r.Time.TotalSeconds:0.00}s{Environment.NewLine}");

                    // مقارنة طرق الإخفاء الثلاث على أول صورة
                    if (file == samples[0])
                        foreach (HideMethod m in Enum.GetValues<HideMethod>())
                            Save(Anonymizer.Hide(img, r.Sensitive, m), $"method_{m}.jpg");
                });
            }

            // 2) لقطة شاشة للتبويب الأول
            await form.OpenImageAsync(samples[0]);
            await Task.Delay(500);
            Capture(form, "ui_1_anonymize.png");

            // 3) لقطة شاشة للتبويب الثاني بعد التقييم
            form.ShowTab(1);
            await form.RunEvaluationAsync();
            await Task.Delay(500);
            Capture(form, "ui_2_evaluation.png");
            File.Copy(Path.Combine(AppPaths.Results, "evaluation_chart.png"),
                Path.Combine(AppPaths.DocsImages, "evaluation_chart.png"), overwrite: true);

            form.Close();
        };
        Application.Run(form);
    }

    /// <summary>تقييم بدون واجهة عند حد ثقة معين (لجدول مقارنة الحدود في التقرير).</summary>
    public static void Evaluate(float confidence)
    {
        using var p = new AnonymizationPipeline();
        string folder = Path.Combine(AppPaths.Results, $"conf_{confidence:0.00}");
        Directory.CreateDirectory(folder);
        var log = new List<string>();
        var rows = new List<EvalResult>
        {
            Evaluator.Evaluate("Faces", Path.Combine(AppPaths.TestData, "faces"), i => p.DetectFaces(i, confidence), log.Add),
            Evaluator.Evaluate("Plates", Path.Combine(AppPaths.TestData, "plates"), i => p.DetectPlates(i, confidence), log.Add),
            Evaluator.Evaluate("ID Numbers", Path.Combine(AppPaths.TestData, "numbers"), i => p.DetectNumbers(i), log.Add),
        };
        rows.Add(Evaluator.Total(rows));
        Evaluator.SaveReport(rows, confidence, folder);
        File.WriteAllLines(Path.Combine(folder, "per_image_log.txt"), log);
    }

    private static void Save(Bitmap bmp, string fileName) =>
        bmp.Save(Path.Combine(AppPaths.DocsImages, fileName), ImageFormat.Jpeg);

    /// <summary>يلتقط صورة للنافذة كما تظهر على الشاشة (نجعلها في الأمام أولاً).</summary>
    private static void Capture(Form form, string fileName)
    {
        form.TopMost = true;
        form.Activate();
        Application.DoEvents();
        Thread.Sleep(400);
        Application.DoEvents();

        var area = form.Bounds;
        using var bmp = new Bitmap(area.Width, area.Height);
        using (var g = Graphics.FromImage(bmp))
            g.CopyFromScreen(area.Location, Point.Empty, area.Size);
        bmp.Save(Path.Combine(AppPaths.DocsImages, fileName), ImageFormat.Png);
        form.TopMost = false;
    }
}
