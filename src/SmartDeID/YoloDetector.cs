using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;

namespace SmartDeID;

/// <summary>
/// يشغّل نموذج YOLO (ملف ONNX) على صورة ويرجع قائمة الأجسام المكتشفة.
///
/// أربع خطوات فقط:
///   1) تجهيز الصورة: تصغيرها إلى 640×640 مع الحفاظ على النسبة (Letterbox)
///   2) تحويل الألوان إلى أرقام بين 0 و 1 (Tensor بشكل [1, 3, 640, 640])
///   3) تشغيل النموذج عبر ONNX Runtime
///   4) قراءة الجدول الناتج: كل صف = [x1, y1, x2, y2, الثقة, رقم الفئة]
///      ثم إرجاع الإحداثيات إلى حجم الصورة الأصلية
///
/// النماذج مُصدَّرة بخاصية end-to-end (YOLO26 + nms=True) لذلك لا نحتاج كتابة NMS هنا.
/// </summary>
public class YoloDetector : IDisposable
{
    private readonly InferenceSession _session;
    private readonly string _inputName;
    private readonly int _size;            // حجم إدخال النموذج (640)

    public string Name { get; }            // اسم مختصر للنموذج (يظهر في الواجهة)
    public string[] ClassNames { get; }    // أسماء الفئات المخزنة داخل ملف ONNX

    public YoloDetector(string onnxPath, string name)
    {
        Name = name;
        _session = new InferenceSession(onnxPath);
        _inputName = _session.InputMetadata.Keys.First();
        _size = _session.InputMetadata[_inputName].Dimensions[2];
        ClassNames = ReadClassNames(_session.ModelMetadata.CustomMetadataMap);
    }

    public List<Detection> Detect(Bitmap image, float minConfidence)
    {
        // ---------- 1) Letterbox: تصغير مع الحفاظ على النسبة وتعبئة الباقي باللون الرمادي ----------
        float scale = Math.Min((float)_size / image.Width, (float)_size / image.Height);
        int newW = (int)Math.Round(image.Width * scale);
        int newH = (int)Math.Round(image.Height * scale);
        int padX = (_size - newW) / 2;
        int padY = (_size - newH) / 2;

        using var canvas = new Bitmap(_size, _size, PixelFormat.Format24bppRgb);
        using (var g = Graphics.FromImage(canvas))
        {
            g.Clear(Color.FromArgb(114, 114, 114));
            g.InterpolationMode = InterpolationMode.HighQualityBilinear;
            g.DrawImage(image, padX, padY, newW, newH);
        }

        // ---------- 2) الصورة ← أرقام (Tensor) ----------
        var input = new DenseTensor<float>(new[] { 1, 3, _size, _size });
        Span<float> buffer = input.Buffer.Span;
        int plane = _size * _size;                          // عدد البكسلات في القناة الواحدة

        var data = canvas.LockBits(new Rectangle(0, 0, _size, _size), ImageLockMode.ReadOnly, PixelFormat.Format24bppRgb);
        var bytes = new byte[data.Stride * _size];
        Marshal.Copy(data.Scan0, bytes, 0, bytes.Length);
        canvas.UnlockBits(data);

        for (int y = 0; y < _size; y++)
        {
            for (int x = 0; x < _size; x++)
            {
                int i = y * data.Stride + x * 3;            // ترتيب الألوان في الذاكرة: B G R
                int p = y * _size + x;
                buffer[p] = bytes[i + 2] / 255f;            // القناة 0 = الأحمر R
                buffer[plane + p] = bytes[i + 1] / 255f;    // القناة 1 = الأخضر G
                buffer[2 * plane + p] = bytes[i] / 255f;    // القناة 2 = الأزرق B
            }
        }

        // ---------- 3) تشغيل النموذج ----------
        using var results = _session.Run(new[] { NamedOnnxValue.CreateFromTensor(_inputName, input) });
        var output = results[0].AsTensor<float>();         // الشكل: [1, عدد الصفوف, 6 أو أكثر]

        // ---------- 4) قراءة النتائج وإرجاعها لحجم الصورة الأصلية ----------
        var detections = new List<Detection>();
        int rows = output.Dimensions[1];
        for (int r = 0; r < rows; r++)
        {
            float confidence = output[0, r, 4];
            if (confidence < minConfidence) continue;      // نتجاهل الاكتشافات الضعيفة

            int classId = (int)output[0, r, 5];
            float x1 = (output[0, r, 0] - padX) / scale;
            float y1 = (output[0, r, 1] - padY) / scale;
            float x2 = (output[0, r, 2] - padX) / scale;
            float y2 = (output[0, r, 3] - padY) / scale;

            x1 = Math.Clamp(x1, 0, image.Width); x2 = Math.Clamp(x2, 0, image.Width);
            y1 = Math.Clamp(y1, 0, image.Height); y2 = Math.Clamp(y2, 0, image.Height);
            if (x2 - x1 < 2 || y2 - y1 < 2) continue;

            detections.Add(new Detection
            {
                Label = classId < ClassNames.Length ? ClassNames[classId] : classId.ToString(),
                Confidence = confidence,
                Box = RectangleF.FromLTRB(x1, y1, x2, y2),
                Source = Name
            });
        }
        return detections;
    }

    /// <summary>
    /// Ultralytics يخزن أسماء الفئات داخل ملف ONNX بهذا الشكل: {0: 'person', 1: 'bicycle', ...}
    /// </summary>
    private static string[] ReadClassNames(IDictionary<string, string> metadata)
    {
        if (!metadata.TryGetValue("names", out var text)) return Array.Empty<string>();
        var matches = Regex.Matches(text, @"(\d+):\s*['""](.*?)['""]\s*[,}]");
        var names = new string[matches.Count];
        foreach (Match m in matches)
            names[int.Parse(m.Groups[1].Value)] = m.Groups[2].Value;
        return names;
    }

    public void Dispose() => _session.Dispose();
}
