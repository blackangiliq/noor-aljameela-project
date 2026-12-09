using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace SmartDeID;

/// <summary>طرق إخفاء المعلومة.</summary>
public enum HideMethod
{
    Blur,       // تمويه (ضبابية قوية)
    Pixelate,   // بكسلة (مربعات كبيرة)
    BlackBox    // مربع أسود (الأكثر أماناً)
}

/// <summary>
/// يطمس المناطق الحساسة في الصورة. يعمل على نسخة جديدة ولا يغيّر الصورة الأصلية.
/// </summary>
public static class Anonymizer
{
    /// <summary>نوسّع كل مربع 15% حتى نغطي أطراف الوجه أو اللوحة بالكامل.</summary>
    public const float Padding = 0.15f;

    public static Bitmap Hide(Bitmap source, IEnumerable<Detection> targets, HideMethod method)
    {
        var result = new Bitmap(source.Width, source.Height, PixelFormat.Format24bppRgb);
        using var g = Graphics.FromImage(result);
        g.DrawImage(source, 0, 0, source.Width, source.Height);

        foreach (var d in targets)
        {
            Rectangle area = Grow(d.Box, result.Size);
            if (area.Width < 2 || area.Height < 2) continue;

            switch (method)
            {
                case HideMethod.BlackBox:
                    g.FillRectangle(Brushes.Black, area);
                    break;
                case HideMethod.Pixelate:
                    ShrinkAndStretch(result, g, area, blocks: 8, InterpolationMode.NearestNeighbor);
                    break;
                default:
                    ShrinkAndStretch(result, g, area, blocks: 4, InterpolationMode.HighQualityBicubic);
                    break;
            }
        }
        return result;
    }

    /// <summary>
    /// فكرة التمويه والبكسلة واحدة: نصغّر المنطقة جداً (فتضيع التفاصيل) ثم نكبّرها مرة أخرى.
    ///   - البكسلة: نكبّر بدون تنعيم ← تظهر مربعات واضحة
    ///   - التمويه: نكبّر مع تنعيم ← تظهر ضبابية ناعمة
    /// </summary>
    private static void ShrinkAndStretch(Bitmap image, Graphics g, Rectangle area, int blocks, InterpolationMode stretchMode)
    {
        int smallW = Math.Max(1, Math.Min(blocks, area.Width));
        int smallH = Math.Max(1, (int)Math.Round(smallW * (double)area.Height / area.Width));

        using var piece = image.Clone(area, image.PixelFormat);
        using var small = new Bitmap(smallW, smallH, PixelFormat.Format24bppRgb);
        using (var gs = Graphics.FromImage(small))
        {
            gs.InterpolationMode = InterpolationMode.HighQualityBilinear;   // متوسط الألوان
            gs.DrawImage(piece, 0, 0, smallW, smallH);
        }

        using var edges = new ImageAttributes();
        edges.SetWrapMode(WrapMode.TileFlipXY);                           // يمنع ظهور حواف داكنة
        g.InterpolationMode = stretchMode;
        g.PixelOffsetMode = PixelOffsetMode.Half;
        g.DrawImage(small, area, 0, 0, smallW, smallH, GraphicsUnit.Pixel, edges);
    }

    /// <summary>يوسّع المربع بنسبة Padding ويبقيه داخل حدود الصورة.</summary>
    public static Rectangle Grow(RectangleF box, Size imageSize)
    {
        float dx = box.Width * Padding / 2, dy = box.Height * Padding / 2;
        int x1 = (int)Math.Max(0, box.Left - dx);
        int y1 = (int)Math.Max(0, box.Top - dy);
        int x2 = (int)Math.Min(imageSize.Width, Math.Ceiling(box.Right + dx));
        int y2 = (int)Math.Min(imageSize.Height, Math.Ceiling(box.Bottom + dy));
        return Rectangle.FromLTRB(x1, y1, x2, y2);
    }
}
