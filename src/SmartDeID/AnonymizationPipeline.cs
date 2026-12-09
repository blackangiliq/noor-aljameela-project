using System.Diagnostics;
using System.Drawing;

namespace SmartDeID;

/// <summary>خيارات المستخدم: ماذا نخفي وكيف.</summary>
public class PipelineOptions
{
    public bool HideFaces { get; set; } = true;
    public bool HidePlates { get; set; } = true;
    public bool HideNumbers { get; set; } = true;
    public bool HidePersons { get; set; } = false;   // إخفاء جسم الشخص بالكامل (اختياري)
    public HideMethod Method { get; set; } = HideMethod.Blur;
    public float Confidence { get; set; } = 0.35f;   // حد الثقة: أقل منه نتجاهل الاكتشاف
}

/// <summary>نتيجة معالجة صورة واحدة.</summary>
public class PipelineResult
{
    public List<Detection> Objects { get; set; } = new();     // كل ما تعرّف عليه YOLO26x (80 فئة)
    public List<Detection> Sensitive { get; set; } = new();   // ما تم إخفاؤه فعلاً
    public Bitmap Preview { get; set; }                       // الأصلية + مربعات الاكتشاف
    public Bitmap Output { get; set; }                        // الصورة بعد إلغاء الهوية
    public TimeSpan Time { get; set; }
}

/// <summary>
/// قلب البرنامج: يجمع النماذج الأربعة ويشغّلها بالترتيب على الصورة.
///
///   الصورة ─┬─► YOLO26x        ← كل الأجسام (أشخاص، سيارات، حقائب ...)
///           ├─► YOLO26m-face   ← الوجوه
///           ├─► YOLO11x-plate  ← لوحات السيارات (في الصورة كاملة + داخل كل سيارة)
///           └─► Tesseract OCR  ← الأرقام الحساسة
///                     ▼
///               Anonymizer (تمويه / بكسلة / مربع أسود)
///                     ▼
///             الصورة الآمنة بعد إلغاء الهوية
/// </summary>
public class AnonymizationPipeline : IDisposable
{
    public const string GeneralModel = "yolo26x.onnx";
    public const string FaceModel = "yolo26m-face.onnx";
    public const string PlateModel = "yolo11x-plate.onnx";
    public static readonly string[] ModelFiles = { GeneralModel, FaceModel, PlateModel };

    public YoloDetector General { get; }
    public YoloDetector Faces { get; }
    public YoloDetector Plates { get; }
    public SensitiveNumberDetector Numbers { get; }

    public AnonymizationPipeline()
    {
        General = new YoloDetector(Path.Combine(AppPaths.Models, GeneralModel), "YOLO26x");
        Faces = new YoloDetector(Path.Combine(AppPaths.Models, FaceModel), "YOLO26m-face");
        Plates = new YoloDetector(Path.Combine(AppPaths.Models, PlateModel), "YOLO11x-plate");
        Numbers = new SensitiveNumberDetector(AppPaths.Tessdata);
    }

    private static readonly string[] Vehicles = { "car", "truck", "bus", "motorcycle" };

    // كل كاشف يرجع أسماء موحّدة حتى يسهل التعامل معها
    public List<Detection> DetectFaces(Bitmap img, float conf) => Rename(Faces.Detect(img, conf), Labels.Face);
    public List<Detection> DetectNumbers(Bitmap img) => Numbers.Detect(img);

    /// <summary>
    /// اللوحات على مرحلتين (Two-stage):
    ///   1) نبحث عن اللوحات في الصورة كاملة
    ///   2) نقصّ كل مركبة وجدها YOLO26x ونبحث داخلها، فتصبح اللوحة أكبر ويسهل اكتشافها
    ///      (مهم للوحات الصغيرة أو البعيدة أو المهتزة)
    /// </summary>
    public List<Detection> DetectPlates(Bitmap img, float conf, List<Detection> objects = null)
    {
        var plates = Plates.Detect(img, conf);
        objects ??= General.Detect(img, conf);

        var vehicles = objects
            .Where(o => Vehicles.Contains(o.Label) && o.Box.Width >= 100)
            .OrderByDescending(o => o.Box.Width * o.Box.Height)
            .Take(6);                                         // أكبر 6 مركبات فقط حتى يبقى البرنامج سريعاً

        foreach (var v in vehicles)
        {
            var area = Rectangle.Intersect(Rectangle.Round(v.Box), new Rectangle(0, 0, img.Width, img.Height));
            using var crop = img.Clone(area, img.PixelFormat);
            foreach (var p in Plates.Detect(crop, conf))
            {
                // نرجع الإحداثيات من داخل القصاصة إلى الصورة الكاملة
                p.Box = new RectangleF(p.Box.X + area.X, p.Box.Y + area.Y, p.Box.Width, p.Box.Height);
                bool duplicate = plates.Any(q => Evaluator.IoU(q.Box, p.Box) > 0.3f);
                if (!duplicate) plates.Add(p);
            }
        }
        return Rename(plates, Labels.Plate);
    }

    public PipelineResult Run(Bitmap image, PipelineOptions options)
    {
        var timer = Stopwatch.StartNew();

        // 1) التعرف على كل ما في الصورة (للعرض والتحليل)
        var objects = General.Detect(image, options.Confidence);

        // 2) البحث عن المعلومات الحساسة
        var sensitive = new List<Detection>();
        if (options.HideFaces) sensitive.AddRange(DetectFaces(image, options.Confidence));
        if (options.HidePlates) sensitive.AddRange(DetectPlates(image, options.Confidence, objects));
        if (options.HideNumbers) sensitive.AddRange(DetectNumbers(image));
        if (options.HidePersons) sensitive.AddRange(objects.Where(o => o.Label == Labels.Person));

        // 3) الإخفاء
        var output = Anonymizer.Hide(image, sensitive, options.Method);

        return new PipelineResult
        {
            Objects = objects,
            Sensitive = sensitive,
            Preview = ImageHelper.DrawDetections(image, objects, sensitive),
            Output = output,
            Time = timer.Elapsed
        };
    }

    private static List<Detection> Rename(List<Detection> list, string label)
    {
        foreach (var d in list) d.Label = label;
        return list;
    }

    public void Dispose()
    {
        General.Dispose();
        Faces.Dispose();
        Plates.Dispose();
        Numbers.Dispose();
    }
}
