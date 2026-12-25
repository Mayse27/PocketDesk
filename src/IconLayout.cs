// PocketDesk · 图标网格重排：分区尺寸变化后，把固定的图标坐标按新容量重新排好
using System;
using System.Collections.Generic;
using System.Drawing;

namespace PocketDesk
{
    internal static class IconLayoutEngine
    {
        public const int GridTop = 44;      // 与 FenceForm.TitleHeight + 4 对齐
        public const int CellW = 128;       // 与 FenceForm.CellW 对齐
        public const int CellH = 120;       // 与 FenceForm.CellH 对齐
        public const int PadX = 10;         // 与 FenceForm.PadX 对齐
        public const int BottomGap = 6;
        public const int PagerReserve = 24;

        public static int GridCols(int cw)
        {
            return Math.Max(1, (cw - 2 * PadX) / CellW);
        }

        public static int GridLeft(int cw, int cols)
        {
            return PadX + Math.Max(0, (cw - 2 * PadX - cols * CellW) / 2);
        }

        /// <summary>和自动网格同一套容量算法：图标多于第一屏时，要给底部分页条留 24px。</summary>
        public static int RowsForItems(int width, int height, int itemCount)
        {
            int cols = GridCols(width);
            int rows = Math.Max(0, (height - GridTop - BottomGap) / CellH);
            if (rows > 0 && itemCount > cols * rows)
                rows = Math.Max(1, (height - GridTop - BottomGap - PagerReserve) / CellH);
            return rows;
        }

        /// <summary>保存的位置是否来自另一套网格容量（或旧版没有网格记录），需要按当前尺寸重排。</summary>
        public static bool NeedsReflow(FenceData data, int width, int height, int itemCount)
        {
            if (data == null || !data.HasIconPositions) return false;
            int cols = GridCols(width);
            int rows = RowsForItems(width, height, itemCount);
            return data.IconLayoutCols != cols || data.IconLayoutRows != rows
                || data.IconLayoutWidth != width || data.IconLayoutHeight != height;
        }

        /// <summary>
        /// 删除/还回/拖出/回收图标之后，吸附模式下把剩下的固定位置按原阅读顺序向前补齐，页数也随之减少。
        /// 自由摆放模式、折叠状态或本来就没有固定位置时不介入。
        /// </summary>
        public static bool CompactAfterRemoval(FenceData data, List<string> visible, int width, int height,
            bool snapEnabled, bool collapsed)
        {
            if (data == null || !data.HasIconPositions || !snapEnabled || collapsed
                || visible == null || visible.Count == 0) return false;
            List<string> before = new List<string>(data.IconPositions ?? new List<string>());
            int oldCols = data.IconLayoutCols, oldRows = data.IconLayoutRows;
            int oldW = data.IconLayoutWidth, oldH = data.IconLayoutHeight;
            bool wasCustom = data.IconLayoutCustom;
            Reflow(data, visible, width, height);
            bool same = !wasCustom && oldCols == data.IconLayoutCols && oldRows == data.IconLayoutRows
                && oldW == data.IconLayoutWidth && oldH == data.IconLayoutHeight
                && before.Count == data.IconPositions.Count;
            if (same)
            {
                for (int i = 0; i < before.Count; i++)
                    if (!string.Equals(before[i], data.IconPositions[i], StringComparison.Ordinal)) { same = false; break; }
            }
            return !same;
        }

        /// <summary>
        /// 拖动中的图标吸附到最近的格子。那一格如果已经有别的图标，就把对方记到 swapWith：
        /// 松手时两个图标互换位置（满页也能调换，不会再把拖动的图标弹回原位）。
        /// </summary>
        public static Point SnapToCell(FenceData data, List<string> visible, string name,
            int rawX, int rawY, int posPage, int width, int height, int pageCount, out string swapWith)
        {
            swapWith = null;
            int cols = GridCols(width);
            int rows = Math.Max(1, (height - GridTop - BottomGap - (pageCount > 1 ? PagerReserve : 0)) / CellH);
            int startX = GridLeft(width, cols);
            int wantCol = (int)Math.Round((rawX - startX) / (double)CellW);
            int wantRow = (int)Math.Round((rawY - GridTop) / (double)CellH);
            wantCol = Math.Max(0, Math.Min(cols - 1, wantCol));
            wantRow = Math.Max(0, Math.Min(rows - 1, wantRow));
            int wantX = startX + wantCol * CellW;
            int wantY = GridTop + wantRow * CellH;
            Rectangle want = new Rectangle(wantX, wantY, CellW, CellH);

            if (visible != null)
            {
                foreach (string other in visible)
                {
                    if (string.IsNullOrEmpty(other) || string.Equals(other, name, StringComparison.OrdinalIgnoreCase)) continue;
                    int op, ox, oy;
                    if (!data.TryGetIconPosition(other, out op, out ox, out oy) || op != posPage) continue;
                    if (new Rectangle(ox, oy, CellW, CellH).IntersectsWith(want))
                    {
                        swapWith = other;
                        break;
                    }
                }
            }
            return new Point(wantX, wantY);
        }

        private sealed class PositionedName
        {
            public string Name;
            public bool HasPosition;
            public int Page;
            public int X;
            public int Y;
            public int OriginalOrder;
        }

        /// <summary>
        /// 把已固定的图标按“原来阅读顺序”（页 → 行 → 列）重新放进当前宽度、高度对应的网格。
        /// 变大了，后面的页会补进前面页的空位；变小了，放不下的顺延到后面的页。
        /// 用完清空旧坐标（包括已经不存在的条目），并记录这次排布对应的网格容量。
        /// </summary>
        public static void Reflow(FenceData data, List<string> visible, int width, int height)
        {
            if (data == null || visible == null || visible.Count == 0) return;
            int cols = GridCols(width);
            int rows = RowsForItems(width, height, visible.Count);
            if (rows <= 0) rows = 1;
            int total = cols * rows;
            if (total <= 0) return;

            List<PositionedName> ordered = new List<PositionedName>();
            for (int i = 0; i < visible.Count; i++)
            {
                string name = visible[i];
                if (string.IsNullOrEmpty(name)) continue;
                PositionedName e = new PositionedName();
                e.Name = name;
                e.OriginalOrder = i;
                int pp, px, py;
                e.HasPosition = data.TryGetIconPosition(name, out pp, out px, out py);
                e.Page = pp; e.X = px; e.Y = py;
                ordered.Add(e);
            }
            ordered.Sort(delegate(PositionedName a, PositionedName b)
            {
                if (a.HasPosition != b.HasPosition) return a.HasPosition ? -1 : 1;
                if (a.HasPosition)
                {
                    int c = a.Page.CompareTo(b.Page);
                    if (c != 0) return c;
                    c = a.Y.CompareTo(b.Y);
                    if (c != 0) return c;
                    c = a.X.CompareTo(b.X);
                    if (c != 0) return c;
                }
                return a.OriginalOrder.CompareTo(b.OriginalOrder);
            });

            int startX = GridLeft(width, cols);
            if (data.IconPositions == null) data.IconPositions = new List<string>();
            data.IconPositions.Clear();
            for (int i = 0; i < ordered.Count; i++)
            {
                int pg = i / total;
                int k = i % total;
                int px = startX + (k % cols) * CellW;
                int py = GridTop + (k / cols) * CellH;
                data.SetIconPosition(ordered[i].Name, pg, px, py);
            }
            data.IconLayoutCols = cols;
            data.IconLayoutRows = rows;
            data.IconLayoutWidth = width;
            data.IconLayoutHeight = height;
            data.IconLayoutCustom = false;
        }
    }
}
