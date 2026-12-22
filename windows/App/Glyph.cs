// MagicBridge - the icon: two screens joined by an arc. The same drawing as
// mac/App/Glyph.swift and shared/make-icons.swift.
using System.Drawing;
using System.Drawing.Drawing2D;

namespace MagicBridge
{
    static class Glyph
    {
        // Draws into a square of the given side; y grows downwards here.
        public static void Draw(Graphics graphics, float side, Color color)
        {
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (Pen pen = new Pen(color, side * 0.085f)
            {
                StartCap = LineCap.Round,
                EndCap = LineCap.Round,
                LineJoin = LineJoin.Round
            })
            {
                foreach (float x in new float[] { 0.08f, 0.58f })
                {
                    GraphicsPath screen = Rounded(
                        side * x,
                        side * 0.52f,
                        side * 0.34f,
                        side * 0.26f,
                        side * 0.05f);
                    graphics.DrawPath(pen, screen);
                }

                graphics.DrawBezier(
                    pen,
                    side * 0.25f, side * 0.44f,
                    side * 0.35f, side * 0.14f,
                    side * 0.65f, side * 0.14f,
                    side * 0.75f, side * 0.44f);
            }
        }

        static GraphicsPath Rounded(float x, float y, float width, float height, float radius)
        {
            GraphicsPath path = new GraphicsPath();
            float diameter = radius * 2;
            float right = x + width - diameter;
            float bottom = y + height - diameter;
            path.AddArc(x, y, diameter, diameter, 180, 90);
            path.AddArc(right, y, diameter, diameter, 270, 90);
            path.AddArc(right, bottom, diameter, diameter, 0, 90);
            path.AddArc(x, bottom, diameter, diameter, 90, 90);
            path.CloseFigure();

            return path;
        }
    }
}
