// MagicBridge - the icon: two screens joined by an arc. The same drawing as mac/Glyph.swift
// and assets/make-icons.swift.
using System.Drawing;
using System.Drawing.Drawing2D;

namespace MagicBridge
{
    static class Glyph
    {
        // Draws into a square of side s; y grows downwards here.
        public static void Draw(Graphics g, float s, Color c)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (Pen p = new Pen(c, s * 0.085f)
            {
                StartCap = LineCap.Round,
                EndCap = LineCap.Round,
                LineJoin = LineJoin.Round
            })
            {
                foreach (float x in new float[] { 0.08f, 0.58f })
                    g.DrawPath(p, Rounded(s * x, s * 0.52f, s * 0.34f, s * 0.26f, s * 0.05f));
                g.DrawBezier(
                    p,
                    s * 0.25f, s * 0.44f,
                    s * 0.35f, s * 0.14f,
                    s * 0.65f, s * 0.14f,
                    s * 0.75f, s * 0.44f);
            }
        }

        static GraphicsPath Rounded(float x, float y, float w, float h, float r)
        {
            GraphicsPath p = new GraphicsPath();
            float d = r * 2;
            p.AddArc(x, y, d, d, 180, 90);
            p.AddArc(x + w - d, y, d, d, 270, 90);
            p.AddArc(x + w - d, y + h - d, d, d, 0, 90);
            p.AddArc(x, y + h - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }
    }
}
