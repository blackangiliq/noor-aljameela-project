using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;

namespace SmartDeID;

/// <summary>
/// يصنع صور "بطاقات تجريبية" وهمية لاختبار كاشف الأرقام الحساسة.
/// كل البيانات عشوائية ومكتوب عليها SAMPLE، ولا تشبه أي بطاقة رسمية حقيقية.
/// لأننا نحن من رسم الرقم، نعرف مكانه بالضبط ← نكتبه كإجابة صحيحة (label).
///
/// تشغيله (مرة واحدة فقط، الصور موجودة جاهزة في testdata/numbers):
///     SmartDeID.exe --make-cards testdata/numbers 30
/// </summary>
public static class TestCardGenerator
{
    private static readonly string[] Names =
        { "سارة علي", "أحمد حسن", "نور محمد", "زينب كريم", "يوسف عمر", "مريم خالد", "حسين جاسم", "فاطمة سعد" };
    private static readonly string[] Fonts = { "Arial", "Tahoma", "Segoe UI", "Times New Roman" };

    public static void Generate(string folder, int count, int seed = 7)
    {
        var rnd = new Random(seed);
        Directory.CreateDirectory(Path.Combine(folder, "images"));
        Directory.CreateDirectory(Path.Combine(folder, "labels"));

        for (int n = 1; n <= count; n++)
        {
            var numberBoxes = new List<RectangleF>();
            using var card = DrawCard(rnd, numberBoxes);

            // نضع البطاقة فوق خلفية (كأنها صورة ملتقطة بالهاتف) بحجم ومكان عشوائي
            const int W = 1280, H = 960;
            using var photo = new Bitmap(W, H, PixelFormat.Format24bppRgb);
            using (var g = Graphics.FromImage(photo))
            {
                int shade = rnd.Next(60, 170);
                g.Clear(Color.FromArgb(shade, shade - 10 + rnd.Next(20), shade - 25));
                for (int k = 0; k < 400; k++)   // نقاط عشوائية تشبه ملمس الطاولة
                {
                    int v = rnd.Next(40, 200);
                    using var dot = new SolidBrush(Color.FromArgb(40, v, v, v));
                    g.FillEllipse(dot, rnd.Next(W), rnd.Next(H), rnd.Next(2, 14), rnd.Next(2, 14));
                }

                float scale = 0.8f + (float)rnd.NextDouble() * 0.45f;
                float ox = rnd.Next(10, (int)(W - card.Width * scale) - 10);
                float oy = rnd.Next(10, (int)(H - card.Height * scale) - 10);
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.DrawImage(card, ox, oy, card.Width * scale, card.Height * scale);

                for (int i = 0; i < numberBoxes.Count; i++)
                {
                    var b = numberBoxes[i];
                    numberBoxes[i] = new RectangleF(ox + b.X * scale, oy + b.Y * scale, b.Width * scale, b.Height * scale);
                }
            }

            string name = $"card_{n:000}";
            SaveJpeg(photo, Path.Combine(folder, "images", name + ".jpg"), rnd.Next(70, 92));
            File.WriteAllLines(Path.Combine(folder, "labels", name + ".txt"), numberBoxes.Select(b =>
                string.Format(CultureInfo.InvariantCulture, "0 {0:0.000000} {1:0.000000} {2:0.000000} {3:0.000000}",
                    (b.X + b.Width / 2) / W, (b.Y + b.Height / 2) / H, b.Width / W, b.Height / H)));
        }
    }

    private static Bitmap DrawCard(Random rnd, List<RectangleF> numberBoxes)
    {
        const int W = 860, H = 540;
        var card = new Bitmap(W, H, PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(card);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.AntiAlias;

        // خلفية البطاقة وشريط العنوان
        var hue = Color.FromArgb(rnd.Next(215, 250), rnd.Next(215, 250), rnd.Next(215, 250));
        var band = Color.FromArgb(rnd.Next(20, 90), rnd.Next(60, 120), rnd.Next(90, 160));
        using (var path = Rounded(new RectangleF(0, 0, W - 1, H - 1), 28))
        using (var b = new SolidBrush(hue)) g.FillPath(b, path);
        using (var b = new SolidBrush(band)) g.FillRectangle(b, 14, 14, W - 28, 76);

        string fontName = Fonts[rnd.Next(Fonts.Length)];
        using var header = new Font(fontName, 26, FontStyle.Bold, GraphicsUnit.Pixel);
        using var font = new Font(fontName, rnd.Next(28, 36), GraphicsUnit.Pixel);
        using var ink = new SolidBrush(Color.FromArgb(rnd.Next(10, 50), rnd.Next(10, 50), rnd.Next(10, 60)));
        DrawRight(g, "بطاقة تعريف تجريبية", header, Brushes.White, W - 40, 22);
        g.DrawString("SAMPLE — FOR TESTING ONLY", header, Brushes.White, 36, 30);

        // صورة شخصية رمزية (ليست وجهاً حقيقياً)
        using (var gray = new SolidBrush(Color.FromArgb(150, 160, 170)))
        using (var frame = new SolidBrush(Color.FromArgb(225, 230, 235)))
        {
            g.FillRectangle(frame, 48, 130, 190, 240);
            g.FillEllipse(gray, 103, 165, 80, 80);
            g.FillPie(gray, 68, 255, 150, 150, 180, 180);
        }

        // الحقول: الاسم، التاريخ (ليس حساساً)، الرقم الوطني (حساس)، الهاتف (حساس أحياناً)، رمز قصير (ليس حساساً)
        string birth = $"{rnd.Next(1960, 2006)}/{rnd.Next(1, 13):00}/{rnd.Next(1, 29):00}";
        string national = RandomDigits(rnd, 12);
        national = rnd.Next(3) switch
        {
            0 => national,
            1 => $"{national[..4]} {national[4..8]} {national[8..]}",
            _ => ToArabicDigits(national)
        };

        float right = W - 40, y = 125, step = 72;
        Field(g, card, "الاسم:", Names[rnd.Next(Names.Length)], font, ink, right, y, null);
        Field(g, card, "تاريخ الميلاد:", birth, font, ink, right, y += step, null);
        Field(g, card, "الرقم الوطني:", national, font, ink, right, y += step, numberBoxes);
        if (rnd.Next(2) == 0)
            Field(g, card, "الهاتف:", "07" + RandomDigits(rnd, 2) + " " + RandomDigits(rnd, 3) + " " + RandomDigits(rnd, 4),
                font, ink, right, y += step, numberBoxes);
        Field(g, card, "الرمز:", rnd.Next(1000, 9999).ToString(), font, ink, right, y += step, null);
        return card;
    }

    /// <summary>
    /// يرسم "العنوان: القيمة" من اليمين لليسار. إذا كانت القيمة رقماً حساساً
    /// نحسب مستطيلها الدقيق (حدود الحبر) ونضيفه إلى الإجابات الصحيحة.
    /// </summary>
    private static void Field(Graphics g, Bitmap card, string title, string value, Font font, Brush ink,
        float right, float y, List<RectangleF> truth)
    {
        float titleWidth = DrawRight(g, title, font, ink, right, y);
        float valueRight = right - titleWidth - 18;
        float valueWidth = g.MeasureString(value, font).Width;
        float x = valueRight - valueWidth;

        if (truth == null)
        {
            g.DrawString(value, font, ink, x, y);
            return;
        }

        // نرسم الرقم على طبقة شفافة لنعرف حدوده بالضبط، ثم ننسخ الطبقة إلى البطاقة
        using var layer = new Bitmap(card.Width, card.Height, PixelFormat.Format32bppArgb);
        using (var lg = Graphics.FromImage(layer))
        {
            lg.TextRenderingHint = TextRenderingHint.AntiAlias;
            lg.DrawString(value, font, ink, x, y);
        }
        truth.Add(InkBounds(layer, Rectangle.Round(new RectangleF(x - 4, y - 4, valueWidth + 8, font.Height + 12))));
        g.DrawImage(layer, 0, 0);
    }

    /// <summary>يرسم نصاً عربياً (من اليمين لليسار) بحيث تنتهي حافته اليمنى عند right.</summary>
    private static float DrawRight(Graphics g, string text, Font font, Brush brush, float right, float y)
    {
        using var rtl = new StringFormat(StringFormatFlags.DirectionRightToLeft);
        float w = g.MeasureString(text, font, 1000, rtl).Width;
        g.DrawString(text, font, brush, new RectangleF(right - w, y, w, font.Height * 1.5f), rtl);
        return w;
    }

    private static RectangleF InkBounds(Bitmap layer, Rectangle area)
    {
        area.Intersect(new Rectangle(0, 0, layer.Width, layer.Height));
        int x1 = int.MaxValue, y1 = int.MaxValue, x2 = -1, y2 = -1;
        for (int y = area.Top; y < area.Bottom; y++)
            for (int x = area.Left; x < area.Right; x++)
                if (layer.GetPixel(x, y).A > 60)
                {
                    x1 = Math.Min(x1, x); y1 = Math.Min(y1, y);
                    x2 = Math.Max(x2, x); y2 = Math.Max(y2, y);
                }
        return x2 < 0 ? RectangleF.Empty : RectangleF.FromLTRB(x1, y1, x2 + 1, y2 + 1);
    }

    private static string RandomDigits(Random rnd, int n) =>
        new string(Enumerable.Range(0, n).Select(_ => (char)('0' + rnd.Next(10))).ToArray());

    private static string ToArabicDigits(string s) =>
        new string(s.Select(c => char.IsAsciiDigit(c) ? (char)('٠' + (c - '0')) : c).ToArray());

    private static GraphicsPath Rounded(RectangleF r, float radius)
    {
        var p = new GraphicsPath();
        float d = radius * 2;
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    private static void SaveJpeg(Bitmap bmp, string path, long quality)
    {
        var codec = ImageCodecInfo.GetImageEncoders().First(c => c.FormatID == ImageFormat.Jpeg.Guid);
        using var p = new EncoderParameters(1);
        p.Param[0] = new EncoderParameter(Encoder.Quality, quality);
        bmp.Save(path, codec, p);
    }
}
