using System.Drawing;
using System.Globalization;
using System.Text;

namespace SmartDeID;

/// <summary>
/// نتيجة تقييم فئة واحدة (مثلاً: الوجوه).
///   TP (True Positive)  : جسم حساس موجود فعلاً والبرنامج وجده   ✔
///   FP (False Positive) : البرنامج أخفى شيئاً ليس حساساً          ✘
///   FN (False Negative) : جسم حساس موجود لكن البرنامج لم يجده    ✘ (تسريب للخصوصية!)
/// </summary>
public class EvalResult
{
    public string Category { get; set; } = "";
    public int Images { get; set; }
    public int TP { get; set; }
    public int FP { get; set; }
    public int FN { get; set; }

    public double Precision => TP + FP == 0 ? 0 : (double)TP / (TP + FP);   // من كل ما أخفيناه، كم كان صحيحاً؟
    public double Recall => TP + FN == 0 ? 0 : (double)TP / (TP + FN);      // من كل الحساس الموجود، كم وجدنا؟
    public double F1 => Precision + Recall == 0 ? 0 : 2 * Precision * Recall / (Precision + Recall);
    // في اكتشاف الأجسام لا يوجد TN (لا نعدّ "اللاشيء")، لذلك الدقة = الصحيح ÷ كل الحالات
    public double Accuracy => TP + FP + FN == 0 ? 0 : (double)TP / (TP + FP + FN);
}

/// <summary>
/// يقيس جودة البرنامج: يشغّله على صور نعرف إجابتها الصحيحة مسبقاً (labels)
/// ثم يقارن ما وجده البرنامج بالإجابة الصحيحة باستخدام IoU.
/// </summary>
public static class Evaluator
{
    /// <summary>الاكتشاف يُعتبر صحيحاً إذا تطابق مع الإجابة الصحيحة بنسبة 50% أو أكثر.</summary>
    public const float IouThreshold = 0.5f;

    public static EvalResult Evaluate(string category, string folder,
        Func<Bitmap, List<Detection>> detect, Action<string> log)
    {
        var result = new EvalResult { Category = category };
        var images = Directory.GetFiles(Path.Combine(folder, "images"), "*.jpg").OrderBy(f => f).ToList();

        foreach (var imagePath in images)
        {
            using var image = ImageHelper.Load(imagePath);
            string labelPath = Path.Combine(folder, "labels", Path.GetFileNameWithoutExtension(imagePath) + ".txt");
            var truth = ReadLabels(labelPath, image.Width, image.Height);
            var predictions = detect(image).OrderByDescending(d => d.Confidence).ToList();

            // نطابق كل اكتشاف مع أقرب إجابة صحيحة لم تُستخدم بعد
            var used = new bool[truth.Count];
            int tp = 0, fp = 0;
            foreach (var p in predictions)
            {
                int best = -1;
                float bestIou = IouThreshold;
                for (int k = 0; k < truth.Count; k++)
                {
                    if (used[k]) continue;
                    float iou = IoU(p.Box, truth[k]);
                    if (iou >= bestIou) { bestIou = iou; best = k; }
                }
                if (best >= 0) { used[best] = true; tp++; } else fp++;
            }
            int fn = truth.Count - tp;

            result.Images++;
            result.TP += tp; result.FP += fp; result.FN += fn;
            log($"\u200E{Path.GetFileName(imagePath)}\u200E: الصحيح={truth.Count}  وجدنا={predictions.Count}  TP={tp} FP={fp} FN={fn}");
        }
        return result;
    }

    /// <summary>
    /// IoU = مساحة التقاطع ÷ مساحة الاتحاد. القيمة 1 تعني تطابقاً كاملاً، و 0 لا تقاطع.
    /// </summary>
    public static float IoU(RectangleF a, RectangleF b)
    {
        var inter = RectangleF.Intersect(a, b);
        if (inter.Width <= 0 || inter.Height <= 0) return 0;
        float interArea = inter.Width * inter.Height;
        return interArea / (a.Width * a.Height + b.Width * b.Height - interArea);
    }

    /// <summary>
    /// يقرأ ملف الإجابة الصحيحة بصيغة YOLO: كل سطر = class x_center y_center width height (نسب 0..1)
    /// </summary>
    public static List<RectangleF> ReadLabels(string path, int imageWidth, int imageHeight)
    {
        var boxes = new List<RectangleF>();
        if (!File.Exists(path)) return boxes;
        foreach (var line in File.ReadAllLines(path))
        {
            var v = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (v.Length < 5) continue;
            float cx = Parse(v[1]) * imageWidth, cy = Parse(v[2]) * imageHeight;
            float w = Parse(v[3]) * imageWidth, h = Parse(v[4]) * imageHeight;
            boxes.Add(new RectangleF(cx - w / 2, cy - h / 2, w, h));
        }
        return boxes;
    }

    /// <summary>يجمع نتائج كل الفئات في صف واحد "الإجمالي".</summary>
    public static EvalResult Total(IEnumerable<EvalResult> results) => new()
    {
        Category = "الإجمالي (Overall)",
        Images = results.Sum(r => r.Images),
        TP = results.Sum(r => r.TP),
        FP = results.Sum(r => r.FP),
        FN = results.Sum(r => r.FN)
    };

    /// <summary>يحفظ النتائج في مجلد results: جدول CSV + تقرير Markdown + رسم بياني PNG.</summary>
    public static void SaveReport(List<EvalResult> rows, float confidence, string folder)
    {
        Directory.CreateDirectory(folder);

        var csv = new StringBuilder("Category,Images,TP,FP,FN,Accuracy,Precision,Recall,F1\n");
        foreach (var r in rows)
            csv.AppendLine(string.Join(",", r.Category, r.Images, r.TP, r.FP, r.FN,
                F(r.Accuracy), F(r.Precision), F(r.Recall), F(r.F1)));
        File.WriteAllText(Path.Combine(folder, "evaluation.csv"), csv.ToString(), Encoding.UTF8);

        var md = new StringBuilder();
        md.AppendLine("# نتائج التقييم (Evaluation Results)\n");
        md.AppendLine($"- التاريخ: {DateTime.Now:yyyy-MM-dd HH:mm}");
        md.AppendLine($"- حد الثقة (Confidence): {confidence:0.00}");
        md.AppendLine($"- حد التطابق (IoU): {IouThreshold:0.00}\n");
        md.AppendLine("| الفئة | الصور | TP | FP | FN | Accuracy | Precision | Recall | F1-Score |");
        md.AppendLine("|---|---|---|---|---|---|---|---|---|");
        foreach (var r in rows)
            md.AppendLine($"| {r.Category} | {r.Images} | {r.TP} | {r.FP} | {r.FN} | {P(r.Accuracy)} | {P(r.Precision)} | {P(r.Recall)} | {P(r.F1)} |");
        File.WriteAllText(Path.Combine(folder, "evaluation_report.md"), md.ToString(), Encoding.UTF8);

        using var chart = ChartDrawer.DrawMetrics(rows);
        chart.Save(Path.Combine(folder, "evaluation_chart.png"));
    }

    private static float Parse(string s) => float.Parse(s, CultureInfo.InvariantCulture);
    private static string F(double v) => v.ToString("0.0000", CultureInfo.InvariantCulture);
    public static string P(double v) => (v * 100).ToString("0.0", CultureInfo.InvariantCulture) + "%";
}
