using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;

namespace SmartDeID;

/// <summary>
/// يرسم رسماً بيانياً بالأعمدة للمقاييس الأربعة لكل فئة (بدون أي مكتبة خارجية).
/// </summary>
public static class ChartDrawer
{
    private static readonly string[] Metrics = { "Accuracy", "Precision", "Recall", "F1-Score" };
    private static readonly Color[] Colors =
    {
        ColorTranslator.FromHtml("#257de0"),   // Accuracy  - أزرق
        ColorTranslator.FromHtml("#f47230"),   // Precision - برتقالي
        ColorTranslator.FromHtml("#00b894"),   // Recall    - أخضر مزرق
        ColorTranslator.FromHtml("#f2a600"),   // F1        - أصفر
    };

    public static Bitmap DrawMetrics(List<EvalResult> rows, int width = 1000, int height = 520)
    {
        var bmp = new Bitmap(width, height);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        g.Clear(Color.White);

        using var titleFont = new Font("Segoe UI", 15, FontStyle.Bold, GraphicsUnit.Pixel);
        using var font = new Font("Segoe UI", 13, GraphicsUnit.Pixel);
        using var small = new Font("Segoe UI", 12, GraphicsUnit.Pixel);
        using var textBrush = new SolidBrush(ColorTranslator.FromHtml("#191919"));
        using var mutedBrush = new SolidBrush(ColorTranslator.FromHtml("#666666"));
        using var gridPen = new Pen(ColorTranslator.FromHtml("#e6e6e6"), 1);
        using var axisPen = new Pen(ColorTranslator.FromHtml("#bdbdbd"), 1);

        g.DrawString("نتائج التقييم — Evaluation Results", titleFont, textBrush, 24, 14);

        // مفتاح الألوان (Legend) في الأعلى
        float lx = 24;
        for (int m = 0; m < Metrics.Length; m++)
        {
            using var b = new SolidBrush(Colors[m]);
            g.FillRectangle(b, lx, 52, 12, 12);
            g.DrawString(Metrics[m], font, textBrush, lx + 16, 48);
            lx += 34 + g.MeasureString(Metrics[m], font).Width;
        }

        // منطقة الرسم
        float left = 64, right = width - 24, top = 90, bottom = height - 60;
        float plotH = bottom - top;

        // خطوط الشبكة: 0% 20% 40% ... 100%
        for (int p = 0; p <= 100; p += 20)
        {
            float y = bottom - plotH * p / 100f;
            g.DrawLine(p == 0 ? axisPen : gridPen, left, y, right, y);
            var label = p + "%";
            var size = g.MeasureString(label, small);
            g.DrawString(label, small, mutedBrush, left - size.Width - 6, y - size.Height / 2);
        }

        // الأعمدة
        float groupW = (right - left) / rows.Count;
        float barW = Math.Min(38, (groupW - 40) / Metrics.Length);
        for (int c = 0; c < rows.Count; c++)
        {
            double[] values = { rows[c].Accuracy, rows[c].Precision, rows[c].Recall, rows[c].F1 };
            float groupStart = left + c * groupW + (groupW - barW * Metrics.Length) / 2;
            for (int m = 0; m < Metrics.Length; m++)
            {
                float h = (float)(plotH * values[m]);
                float x = groupStart + m * barW;
                using var brush = new SolidBrush(Colors[m]);
                FillTopRounded(g, brush, x + 1, bottom - h, barW - 2, h, 4);   // فراغ 2 بكسل بين الأعمدة
            }
            var name = rows[c].Category;
            var ns = g.MeasureString(name, font);
            g.DrawString(name, font, textBrush, left + c * groupW + (groupW - ns.Width) / 2, bottom + 12);
        }
        return bmp;
    }

    /// <summary>عمود بزوايا علوية دائرية وقاعدة مستقيمة على المحور.</summary>
    private static void FillTopRounded(Graphics g, Brush brush, float x, float y, float w, float h, float r)
    {
        if (h <= 0) return;
        r = Math.Min(r, Math.Min(w / 2, h));
        using var path = new GraphicsPath();
        path.AddArc(x, y, 2 * r, 2 * r, 180, 90);
        path.AddArc(x + w - 2 * r, y, 2 * r, 2 * r, 270, 90);
        path.AddLine(x + w, y + h, x, y + h);
        path.CloseFigure();
        g.FillPath(brush, path);
    }
}
