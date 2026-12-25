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
            return Inside(w, areas[0]);
        }

        /// <summary>화면 배율이 바뀌어 크기가 달라진 창을, 가장 많이 걸친 화면 안에 다 보이게 옮긴다. 화면보다 크면 줄인다.</summary>
        public static Box Refit(Box w, IList<Box> areas)
        {
            var best = areas[0];
            long most = 0;
            foreach (var a in areas)
            {
                long across = System.Math.Min(w.X + w.Width, a.X + a.Width) - System.Math.Max(w.X, a.X);
                long down = System.Math.Min(w.Y + w.Height, a.Y + a.Height) - System.Math.Max(w.Y, a.Y);
                if (across > 0 && down > 0 && across * down > most) { most = across * down; best = a; }
            }
            return Inside(w, best);
        }

        static Box Inside(Box w, Box p)
        {
            var width = System.Math.Min(w.Width, p.Width);
            var height = System.Math.Min(w.Height, p.Height);
            var x = System.Math.Max(p.X, System.Math.Min(w.X, p.X + p.Width - width));
            var y = System.Math.Max(p.Y, System.Math.Min(w.Y, p.Y + p.Height - height));
            return new Box(x, y, width, height);
        }
    }
}
