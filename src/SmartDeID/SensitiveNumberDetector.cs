using System.Drawing;
using Tesseract;

namespace SmartDeID;

/// <summary>
/// يكتشف الأرقام الحساسة (الرقم الوطني، رقم الهاتف، رقم الحساب) داخل الصورة.
///
/// الفكرة بسيطة:
///   1) قارئ النصوص Tesseract OCR يقرأ كل الكلمات في الصورة مع مكان كل كلمة
///   2) نحوّل الأرقام العربية (٠١٢٣...) إلى أرقام إنجليزية (0123...)
///   3) نجمع الكلمات الرقمية المتجاورة في نفس السطر (مثل: 1998 0412 3456)
///   4) إذا كان مجموع الخانات 8 أو أكثر ← رقم حساس يجب إخفاؤه
///   التاريخ مثل 1998/04/12 لا يُعتبر رقماً حساساً لأن العلامة / تفصل خاناته.
/// </summary>
public class SensitiveNumberDetector : IDisposable
{
    public const int MinDigits = 8;
    private readonly TesseractEngine _engine;

    public SensitiveNumberDetector(string tessdataFolder)
    {
        _engine = new TesseractEngine(tessdataFolder, "eng+ara", EngineMode.LstmOnly);
        _engine.DefaultPageSegMode = PageSegMode.SparseText;   // يبحث عن النص في أي مكان بالصورة
    }

    public List<Detection> Detect(Bitmap image)
    {
        // القارئ يعمل أفضل على النص الكبير، لذلك نكبّر الصور الصغيرة مرتين
        float zoom = Math.Max(image.Width, image.Height) < 1600 ? 2f : 1f;
        using var bigger = new Bitmap(image, (int)(image.Width * zoom), (int)(image.Height * zoom));
        using var png = new MemoryStream();
        bigger.Save(png, System.Drawing.Imaging.ImageFormat.Png);

        using var pix = Pix.LoadFromMemory(png.ToArray());
        using var page = _engine.Process(pix);
        using var it = page.GetIterator();

        var found = new List<Detection>();
        var group = new List<(string Digits, Rect Box, float Conf)>();   // كلمات رقمية متتالية

        void CloseGroup()
        {
            int digits = group.Sum(w => w.Digits.Length);
            if (digits >= MinDigits)
            {
                float x1 = group.Min(w => w.Box.X1), y1 = group.Min(w => w.Box.Y1);
                float x2 = group.Max(w => w.Box.X2), y2 = group.Max(w => w.Box.Y2);
                found.Add(new Detection
                {
                    Label = Labels.Number,
                    Confidence = group.Average(w => w.Conf),
                    Box = RectangleF.FromLTRB(x1 / zoom, y1 / zoom, x2 / zoom, y2 / zoom),
                    Source = "Tesseract OCR"
                });
            }
            group.Clear();
        }

        it.Begin();
        do
        {
            if (it.IsAtBeginningOf(PageIteratorLevel.TextLine)) CloseGroup();   // سطر جديد

            string word = NormalizeDigits(it.GetText(PageIteratorLevel.Word) ?? "").Trim();
            string digits = word.Replace("-", "");

            if (digits.Length > 0 && digits.All(char.IsAsciiDigit) &&
                it.TryGetBoundingBox(PageIteratorLevel.Word, out Rect box))
            {
                group.Add((digits, box, it.GetConfidence(PageIteratorLevel.Word) / 100f));
            }
            else
            {
                CloseGroup();   // كلمة غير رقمية تقطع السلسلة
            }
        } while (it.Next(PageIteratorLevel.Word));
        CloseGroup();

        return found;
    }

    /// <summary>يحوّل ٠١٢٣٤٥٦٧٨٩ (عربية) و ۰۱۲۳۴۵۶۷۸۹ (فارسية) إلى 0123456789.</summary>
    public static string NormalizeDigits(string text)
    {
        var chars = text.ToCharArray();
        for (int i = 0; i < chars.Length; i++)
        {
            if (chars[i] >= '٠' && chars[i] <= '٩') chars[i] = (char)('0' + (chars[i] - '٠'));
            else if (chars[i] >= '۰' && chars[i] <= '۹') chars[i] = (char)('0' + (chars[i] - '۰'));
        }
        return new string(chars);
    }

    public void Dispose() => _engine.Dispose();
}
