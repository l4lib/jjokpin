using System.Collections.Generic;

namespace JjokPin.Core
{
    public struct Box
    {
        public int X, Y, Width, Height;
        public Box(int x, int y, int width, int height) { X = x; Y = y; Width = width; Height = height; }
    }

    public static class Geometry
    {
        /// <summary>창의 제목 줄을 잡을 수 있을 만큼 보이지 않으면 첫 화면(작업 영역) 안으로 옮긴다.</summary>
        public static Box Fit(Box w, IList<Box> areas)
        {
            const int grabWidth = 80, grabHeight = 30;
            foreach (var a in areas)
            {
                var overlapX = System.Math.Min(w.X + w.Width, a.X + a.Width) - System.Math.Max(w.X, a.X);
                var titleVisible = w.Y >= a.Y && w.Y <= a.Y + a.Height - grabHeight;
                if (overlapX >= grabWidth && titleVisible) return w;
            }
            var p = areas[0];
            var width = System.Math.Min(w.Width, p.Width);
            var height = System.Math.Min(w.Height, p.Height);
            var x = System.Math.Max(p.X, System.Math.Min(w.X, p.X + p.Width - width));
            var y = System.Math.Max(p.Y, System.Math.Min(w.Y, p.Y + p.Height - height));
            return new Box(x, y, width, height);
        }
    }
}
