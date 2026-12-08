using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace SwiftClean
{
    public sealed class SpaceTreemapNode
    {
        public string Title { get; set; }
        public string FullPath { get; set; }
        public string TagBadge { get; set; }
        public long Bytes { get; set; }
        public bool IsDirectory { get; set; }
        public bool IsProtectedOrRelocated { get; set; }
        public bool IsHighRedundant { get; set; }
        public int AccentKind { get; set; } // 0=RedundantCoral, 1=WarmAmber, 2=CalmSlate, 3=MutedStone

        public SpaceTreemapNode()
        {
            Title = "";
            FullPath = "";
            TagBadge = "";
        }
    }

    public struct SpaceTreemapCell
    {
        public SpaceTreemapNode Node;
        public Rect Bounds;
        public double ShareRatio;
    }

    /// <summary>
    /// P1-3: 零第三方依赖 Squarified Treemap（Bruls-Huizing-van Wijk 最优长宽比剖分算法）+
    /// 原生 WPF DrawingVisual 硬件加速空间比例色块矩阵组件（支持左键子目录秒级下钻、面包屑回退与右键快捷瘦身/白名单）。
    /// </summary>
    public static class SpaceTreemapEngine
    {
        public static List<SpaceTreemapCell> ComputeSquarifiedLayout(
            IList<SpaceTreemapNode> rawNodes,
            double width,
            double height,
            int maxCells = 24)
        {
            List<SpaceTreemapCell> result = new List<SpaceTreemapCell>();
            if (rawNodes == null || rawNodes.Count == 0 || width <= 2.0 || height <= 2.0)
                return result;

            List<SpaceTreemapNode> valid = new List<SpaceTreemapNode>(rawNodes.Count);
            long totalBytes = 0L;
            for (int i = 0; i < rawNodes.Count; i++)
            {
                SpaceTreemapNode n = rawNodes[i];
                if (n == null || n.Bytes <= 0L) continue;
                valid.Add(n);
                totalBytes += n.Bytes;
            }

            if (valid.Count == 0 || totalBytes <= 0L)
                return result;

            valid.Sort(delegate(SpaceTreemapNode a, SpaceTreemapNode b)
            {
                return b.Bytes.CompareTo(a.Bytes);
            });

            if (maxCells >= 4 && valid.Count > maxCells)
            {
                long tailBytes = 0L;
                int tailCount = valid.Count - (maxCells - 1);
                for (int i = maxCells - 1; i < valid.Count; i++)
                    tailBytes += valid[i].Bytes;

                valid.RemoveRange(maxCells - 1, tailCount);
                SpaceTreemapNode other = new SpaceTreemapNode();
                other.Title = string.Format("其他 {0} 项小体积汇总", tailCount);
                other.FullPath = "";
                other.TagBadge = "汇总项";
                other.Bytes = tailBytes;
                other.IsDirectory = false;
                other.AccentKind = 3;
                valid.Add(other);
            }

            double totalArea = width * height;
            double[] areas = new double[valid.Count];
            for (int i = 0; i < valid.Count; i++)
            {
                areas[i] = ((double)valid[i].Bytes / (double)totalBytes) * totalArea;
            }

            Rect rem = new Rect(0.0, 0.0, width, height);
            List<int> currentRow = new List<int>(16);
            double currentRowArea = 0.0;

            for (int i = 0; i < valid.Count; i++)
            {
                double itemArea = areas[i];
                if (itemArea <= 0.0) continue;

                double shortSide = Math.Min(rem.Width, rem.Height);
                if (shortSide <= 1e-6)
                    break;

                if (currentRow.Count == 0)
                {
                    currentRow.Add(i);
                    currentRowArea = itemArea;
                }
                else
                {
                    double worstBefore = ComputeWorstAspect(currentRow, areas, currentRowArea, shortSide);
                    currentRow.Add(i);
                    double candidateArea = currentRowArea + itemArea;
                    double worstAfter = ComputeWorstAspect(currentRow, areas, candidateArea, shortSide);

                    if (worstAfter <= worstBefore)
                    {
                        currentRowArea = candidateArea;
                    }
                    else
                    {
                        currentRow.RemoveAt(currentRow.Count - 1);
                        FlushRow(currentRow, valid, areas, currentRowArea, totalBytes, ref rem, result);
                        currentRow.Clear();
                        currentRow.Add(i);
                        currentRowArea = itemArea;
                    }
                }
            }

            if (currentRow.Count > 0)
            {
                FlushRow(currentRow, valid, areas, currentRowArea, totalBytes, ref rem, result);
            }

            return result;
        }

        private static double ComputeWorstAspect(List<int> rowIndices, double[] areas, double sumArea, double sideLength)
        {
            if (rowIndices.Count == 0 || sumArea <= 1e-9 || sideLength <= 1e-9)
                return double.MaxValue;

            double minA = double.MaxValue;
            double maxA = 0.0;
            for (int i = 0; i < rowIndices.Count; i++)
            {
                double a = areas[rowIndices[i]];
                if (a < minA) minA = a;
                if (a > maxA) maxA = a;
            }
            if (minA <= 1e-9) return double.MaxValue;

            double s2 = sideLength * sideLength;
            double sum2 = sumArea * sumArea;
            double r1 = (s2 * maxA) / sum2;
            double r2 = sum2 / (s2 * minA);
            return Math.Max(r1, r2);
        }

        private static void FlushRow(
            List<int> rowIndices,
            List<SpaceTreemapNode> nodes,
            double[] areas,
            double rowArea,
            long totalBytes,
            ref Rect rem,
            List<SpaceTreemapCell> output)
        {
            if (rowIndices.Count == 0 || rem.Width <= 1e-6 || rem.Height <= 1e-6)
                return;

            bool horizontalStrip = (rem.Width >= rem.Height);
            if (horizontalStrip)
            {
                // 沿左侧切出一条垂直条带（高度 = rem.Height，宽度 = stripW）
                double stripW = Math.Min(rem.Width, rowArea / rem.Height);
                double curY = rem.Y;
                for (int i = 0; i < rowIndices.Count; i++)
                {
                    int idx = rowIndices[i];
                    double cellH = (i == rowIndices.Count - 1)
                        ? Math.Max(0.0, (rem.Y + rem.Height) - curY)
                        : Math.Min((rem.Y + rem.Height) - curY, (stripW > 1e-6 ? areas[idx] / stripW : 0.0));

                    if (stripW > 0.0 && cellH > 0.0)
                    {
                        SpaceTreemapCell cell = new SpaceTreemapCell();
                        cell.Node = nodes[idx];
                        cell.Bounds = new Rect(rem.X, curY, stripW, cellH);
                        cell.ShareRatio = (double)nodes[idx].Bytes / (double)totalBytes;
                        output.Add(cell);
                    }
                    curY += cellH;
                }
                rem = new Rect(rem.X + stripW, rem.Y, Math.Max(0.0, rem.Width - stripW), rem.Height);
            }
            else
            {
                // 沿顶部切出一条水平条带（宽度 = rem.Width，高度 = stripH）
                double stripH = Math.Min(rem.Height, rowArea / rem.Width);
                double curX = rem.X;
                for (int i = 0; i < rowIndices.Count; i++)
                {
                    int idx = rowIndices[i];
                    double cellW = (i == rowIndices.Count - 1)
                        ? Math.Max(0.0, (rem.X + rem.Width) - curX)
                        : Math.Min((rem.X + rem.Width) - curX, (stripH > 1e-6 ? areas[idx] / stripH : 0.0));

                    if (cellW > 0.0 && stripH > 0.0)
                    {
                        SpaceTreemapCell cell = new SpaceTreemapCell();
                        cell.Node = nodes[idx];
                        cell.Bounds = new Rect(curX, rem.Y, cellW, stripH);
                        cell.ShareRatio = (double)nodes[idx].Bytes / (double)totalBytes;
                        output.Add(cell);
                    }
                    curX += cellW;
                }
                rem = new Rect(rem.X, rem.Y + stripH, rem.Width, Math.Max(0.0, rem.Height - stripH));
            }
        }

        /// <summary>
        /// 秒级扫描任意指定目录的一级子块（子目录体积 + 直属大文件），支撑 Treemap 点击下钻。
        /// </summary>
        public static List<SpaceTreemapNode> ScanDirectoryChildrenNodes(string parentDir, int maxSubDirs = 48)
        {
            List<SpaceTreemapNode> children = new List<SpaceTreemapNode>();
            if (string.IsNullOrEmpty(parentDir) || !Directory.Exists(parentDir))
                return children;

            try
            {
                string[] subDirs = null;
                try { subDirs = Directory.GetDirectories(parentDir); }
                catch { subDirs = null; }

                if (subDirs != null && subDirs.Length > 0)
                {
                    int take = Math.Min(subDirs.Length, maxSubDirs);
                    SpaceTreemapNode[] dirNodes = new SpaceTreemapNode[take];
                    long cutoff7d = DateTime.UtcNow.AddDays(-7).ToFileTimeUtc();

                    Parallel.For(0, take, delegate(int i)
                    {
                        string sd = subDirs[i];
                        if (Win32Native.IsReparsePoint(sd)) return;
                        Win32Native.FastDirMetrics fm = Win32Native.FastScanDirectoryFootprint(sd, cutoff7d, 5, 35000);
                        if (fm.TotalBytes <= 0L) return;

                        SpaceTreemapNode n = new SpaceTreemapNode();
                        n.Title = Path.GetFileName(sd.TrimEnd('\\'));
                        if (string.IsNullOrEmpty(n.Title)) n.Title = sd;
                        n.FullPath = sd;
                        n.Bytes = fm.TotalBytes;
                        n.IsDirectory = true;
                        n.TagBadge = string.Format("{0:N0} 个文件", fm.FileCount);
                        n.AccentKind = ClassifySubfolderAccent(sd);
                        dirNodes[i] = n;
                    });

                    for (int i = 0; i < take; i++)
                    {
                        if (dirNodes[i] != null)
                            children.Add(dirNodes[i]);
                    }
                }

                string[] files = null;
                try { files = Directory.GetFiles(parentDir); }
                catch { files = null; }

                if (files != null)
                {
                    long smallFilesSum = 0L;
                    int smallFilesCnt = 0;
                    for (int i = 0; i < files.Length && i < 500; i++)
                    {
                        try
                        {
                            FileInfo fi = new FileInfo(files[i]);
                            if (!fi.Exists || fi.Length <= 0L) continue;
                            if (fi.Length >= 4L * 1024L * 1024L || files.Length <= 12)
                            {
                                SpaceTreemapNode fn = new SpaceTreemapNode();
                                fn.Title = fi.Name;
                                fn.FullPath = fi.FullName;
                                fn.Bytes = fi.Length;
                                fn.IsDirectory = false;
                                fn.TagBadge = "直属文件";
                                fn.AccentKind = 2;
                                children.Add(fn);
                            }
                            else
                            {
                                smallFilesSum += fi.Length;
                                smallFilesCnt++;
                            }
                        }
                        catch { }
                    }

                    if (smallFilesSum > 0L)
                    {
                        SpaceTreemapNode sf = new SpaceTreemapNode();
                        sf.Title = string.Format("目录直属小文件 ({0} 个)", smallFilesCnt);
                        sf.FullPath = parentDir;
                        sf.Bytes = smallFilesSum;
                        sf.IsDirectory = false;
                        sf.TagBadge = "直属零散文件";
                        sf.AccentKind = 3;
                        children.Add(sf);
                    }
                }
            }
            catch { }

            children.Sort(delegate(SpaceTreemapNode a, SpaceTreemapNode b)
            {
                return b.Bytes.CompareTo(a.Bytes);
            });
            return children;
        }

        private static int ClassifySubfolderAccent(string path)
        {
            string low = (path ?? "").ToLowerInvariant();
            if (low.IndexOf("cache", StringComparison.Ordinal) >= 0 ||
                low.IndexOf("temp", StringComparison.Ordinal) >= 0 ||
                low.IndexOf("node_modules", StringComparison.Ordinal) >= 0 ||
                low.IndexOf("logs", StringComparison.Ordinal) >= 0)
                return 0;
            if (low.IndexOf("backup", StringComparison.Ordinal) >= 0 ||
                low.IndexOf("models", StringComparison.Ordinal) >= 0 ||
                low.IndexOf("packages", StringComparison.Ordinal) >= 0)
                return 1;
            return 2;
        }
    }

    public sealed class SpaceTreemapVisualHost : FrameworkElement
    {
        private readonly DrawingVisual _visual = new DrawingVisual();
        private List<SpaceTreemapNode> _activeNodes = new List<SpaceTreemapNode>();
        private List<SpaceTreemapCell> _cells = new List<SpaceTreemapCell>();
        private int _hoverIndex = -1;
        private readonly ToolTip _sharedTip;

        public Action<SpaceTreemapNode> OnNodeLeftClicked { get; set; }
        public Action<SpaceTreemapNode> OnRequestRelocate { get; set; }
        public Action<SpaceTreemapNode> OnRequestWhitelist { get; set; }
        public Action OnRequestNavigateUp { get; set; }
        public Func<bool> CanNavigateUp { get; set; }

        private static readonly Typeface UiTypeface = new Typeface(
            new FontFamily("Microsoft YaHei UI, Microsoft YaHei, Segoe UI"),
            FontStyles.Normal,
            FontWeights.SemiBold,
            FontStretches.Normal);

        private static readonly Typeface SubTypeface = new Typeface(
            new FontFamily("Microsoft YaHei UI, Microsoft YaHei, Segoe UI"),
            FontStyles.Normal,
            FontWeights.Normal,
            FontStretches.Normal);

        private static readonly Brush[] FillPalette = new Brush[]
        {
            CreateFrozenBrush(226, 98, 79),   // 0: 珊瑚朱砂（高可清理缓存/冗余依赖）
            CreateFrozenBrush(217, 138, 58),  // 1: 暖琥珀（大型模型/备份/可搬家大项）
            CreateFrozenBrush(78, 121, 152),  // 2: 青黛蓝灰（常规应用/业务目录）
            CreateFrozenBrush(134, 142, 150)  // 3: 温润岩灰（已搬家/白名单保护/零散汇总）
        };

        private static readonly Brush[] HoverPalette = new Brush[]
        {
            CreateFrozenBrush(209, 79, 60),
            CreateFrozenBrush(199, 120, 40),
            CreateFrozenBrush(62, 104, 135),
            CreateFrozenBrush(114, 122, 130)
        };

        private static readonly Pen GapPen = CreateFrozenPen(Colors.White, 2.0);
        private static readonly Pen HoverPen = CreateFrozenPen(Color.FromRgb(28, 33, 40), 1.8);

        private static Brush CreateFrozenBrush(byte r, byte g, byte b)
        {
            SolidColorBrush br = new SolidColorBrush(Color.FromRgb(r, g, b));
            br.Freeze();
            return br;
        }

        private static Pen CreateFrozenPen(Color c, double thickness)
        {
            SolidColorBrush br = new SolidColorBrush(c);
            br.Freeze();
            Pen p = new Pen(br, thickness);
            p.Freeze();
            return p;
        }

        public SpaceTreemapVisualHost()
        {
            AddVisualChild(_visual);
            AddLogicalChild(_visual);
            ClipToBounds = true;
            Cursor = Cursors.Hand;

            _sharedTip = new ToolTip
            {
                Background = new SolidColorBrush(Color.FromRgb(30, 34, 42)),
                Foreground = Brushes.White,
                BorderThickness = new Thickness(0),
                Padding = new Thickness(10, 7, 10, 7),
                FontSize = 11.5
            };
            ToolTip = _sharedTip;

            SizeChanged += delegate { Redraw(); };
            MouseMove += OnHostMouseMove;
            MouseLeave += delegate
            {
                if (_hoverIndex != -1)
                {
                    _hoverIndex = -1;
                    _sharedTip.IsOpen = false;
                    Redraw();
                }
            };
            MouseLeftButtonUp += OnHostLeftButtonUp;
            MouseRightButtonUp += OnHostRightButtonUp;
        }

        protected override int VisualChildrenCount
        {
            get { return 1; }
        }

        protected override Visual GetVisualChild(int index)
        {
            if (index != 0) throw new ArgumentOutOfRangeException("index");
            return _visual;
        }

        public IList<SpaceTreemapCell> CurrentCells
        {
            get { return _cells; }
        }

        public void SetNodes(IList<SpaceTreemapNode> nodes)
        {
            _activeNodes = nodes != null ? new List<SpaceTreemapNode>(nodes) : new List<SpaceTreemapNode>();
            _hoverIndex = -1;
            Redraw();
        }

        public void Redraw()
        {
            double w = ActualWidth;
            double h = ActualHeight;
            using (DrawingContext dc = _visual.RenderOpen())
            {
                if (w <= 4.0 || h <= 4.0)
                    return;

                dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, h));
                _cells = SpaceTreemapEngine.ComputeSquarifiedLayout(_activeNodes, w, h, 22);

                double pixelsPerDip = 1.0;
                try
                {
                    PresentationSource src = PresentationSource.FromVisual(this);
                    if (src != null && src.CompositionTarget != null)
                        pixelsPerDip = src.CompositionTarget.TransformToDevice.M11;
                }
                catch { }

                for (int i = 0; i < _cells.Count; i++)
                {
                    SpaceTreemapCell cell = _cells[i];
                    Rect r = cell.Bounds;
                    if (r.Width < 1.5 || r.Height < 1.5) continue;

                    int palIdx = Math.Max(0, Math.Min(FillPalette.Length - 1, cell.Node.AccentKind));
                    bool isHover = (i == _hoverIndex);
                    Brush fill = isHover ? HoverPalette[palIdx] : FillPalette[palIdx];

                    Rect inset = r.Width > 3.0 && r.Height > 3.0
                        ? new Rect(r.X + 1.0, r.Y + 1.0, r.Width - 2.0, r.Height - 2.0)
                        : r;

                    dc.DrawRoundedRectangle(fill, isHover ? HoverPen : GapPen, inset, 4.0, 4.0);

                    if (inset.Width >= 54.0 && inset.Height >= 24.0)
                    {
                        dc.PushClip(new RectangleGeometry(new Rect(inset.X + 4.0, inset.Y + 2.0, Math.Max(1.0, inset.Width - 8.0), Math.Max(1.0, inset.Height - 4.0))));
                        try
                        {
                            string titleText = cell.Node.Title ?? "";
                            FormattedText ftTitle = new FormattedText(
                                titleText,
                                CultureInfo.CurrentCulture,
                                FlowDirection.LeftToRight,
                                UiTypeface,
                                11.2,
                                Brushes.White,
                                pixelsPerDip);
                            ftTitle.MaxTextWidth = Math.Max(10.0, inset.Width - 10.0);
                            ftTitle.MaxLineCount = 1;
                            ftTitle.Trimming = TextTrimming.CharacterEllipsis;
                            dc.DrawText(ftTitle, new Point(inset.X + 6.0, inset.Y + 4.0));

                            if (inset.Height >= 40.0)
                            {
                                string subLine = string.Format("{0} ({1:F1}%)", ByteFormatter.Format(cell.Node.Bytes), cell.ShareRatio * 100.0);
                                FormattedText ftSub = new FormattedText(
                                    subLine,
                                    CultureInfo.CurrentCulture,
                                    FlowDirection.LeftToRight,
                                    SubTypeface,
                                    10.2,
                                    new SolidColorBrush(Color.FromArgb(232, 255, 255, 255)),
                                    pixelsPerDip);
                                ftSub.MaxTextWidth = Math.Max(10.0, inset.Width - 10.0);
                                ftSub.MaxLineCount = 1;
                                ftSub.Trimming = TextTrimming.CharacterEllipsis;
                                dc.DrawText(ftSub, new Point(inset.X + 6.0, inset.Y + 20.0));
                            }
                        }
                        finally
                        {
                            dc.Pop();
                        }
                    }
                }
            }
        }

        private int HitTestCellIndex(Point pt)
        {
            for (int i = 0; i < _cells.Count; i++)
            {
                if (_cells[i].Bounds.Contains(pt))
                    return i;
            }
            return -1;
        }

        private void OnHostMouseMove(object sender, MouseEventArgs e)
        {
            Point pt = e.GetPosition(this);
            int idx = HitTestCellIndex(pt);
            if (idx != _hoverIndex)
            {
                _hoverIndex = idx;
                if (idx >= 0 && idx < _cells.Count)
                {
                    SpaceTreemapCell c = _cells[idx];
                    string hint = c.Node.IsDirectory
                        ? "左键点击：下钻透视内部子目录 · 右键：打开位置 / 无损搬家 / 白名单"
                        : "左键点击：在资源管理器中定位 · 右键：更多操作";
                    _sharedTip.Content = string.Format(
                        "{0}\n占用体积：{1}（占当前视图 {2:F1}%）\n{3}{4}",
                        c.Node.Title,
                        ByteFormatter.Format(c.Node.Bytes),
                        c.ShareRatio * 100.0,
                        string.IsNullOrEmpty(c.Node.FullPath) ? "" : ("路径：" + c.Node.FullPath + "\n"),
                        hint);
                }
                Redraw();
            }
        }

        private void OnHostLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            int idx = HitTestCellIndex(e.GetPosition(this));
            if (idx < 0 || idx >= _cells.Count) return;

            SpaceTreemapNode node = _cells[idx].Node;
            if (OnNodeLeftClicked != null)
            {
                OnNodeLeftClicked(node);
            }
        }

        private void OnHostRightButtonUp(object sender, MouseButtonEventArgs e)
        {
            int idx = HitTestCellIndex(e.GetPosition(this));
            if (idx < 0 || idx >= _cells.Count) return;

            SpaceTreemapNode node = _cells[idx].Node;
            ContextMenu menu = new ContextMenu();

            if (!string.IsNullOrEmpty(node.FullPath))
            {
                MenuItem openItem = new MenuItem { Header = "在资源管理器中定位" };
                openItem.Click += delegate
                {
                    OpenPathInExplorerSafe(node.FullPath, node.IsDirectory);
                };
                menu.Items.Add(openItem);
            }

            if (node.IsDirectory && !string.IsNullOrEmpty(node.FullPath) && OnRequestRelocate != null && !node.IsProtectedOrRelocated)
            {
                string reject;
                if (!SafetyAndRules.IsForbiddenJunctionRelocationSource(node.FullPath, false, out reject))
                {
                    MenuItem relocItem = new MenuItem { Header = "一键跨盘无损搬家 (原位留软链)" };
                    relocItem.Click += delegate { OnRequestRelocate(node); };
                    menu.Items.Add(relocItem);
                }
            }

            if (!string.IsNullOrEmpty(node.FullPath) && OnRequestWhitelist != null)
            {
                MenuItem wlItem = new MenuItem { Header = "加入免扰白名单" };
                wlItem.Click += delegate { OnRequestWhitelist(node); };
                menu.Items.Add(wlItem);
            }

            if (CanNavigateUp != null && CanNavigateUp() && OnRequestNavigateUp != null)
            {
                if (menu.Items.Count > 0) menu.Items.Add(new Separator());
                MenuItem upItem = new MenuItem { Header = "返回上一级空间视图" };
                upItem.Click += delegate { OnRequestNavigateUp(); };
                menu.Items.Add(upItem);
            }

            if (menu.Items.Count > 0)
            {
                menu.PlacementTarget = this;
                menu.IsOpen = true;
            }
        }

        public static void OpenPathInExplorerSafe(string fullPath, bool isDir)
        {
            if (string.IsNullOrEmpty(fullPath)) return;
            try
            {
                if (isDir && Directory.Exists(fullPath))
                {
                    Process.Start(new ProcessStartInfo("explorer.exe", "\"" + fullPath + "\"") { UseShellExecute = true });
                }
                else if (File.Exists(fullPath))
                {
                    Process.Start(new ProcessStartInfo("explorer.exe", "/select,\"" + fullPath + "\"") { UseShellExecute = true });
                }
            }
            catch { }
        }
    }
}
