using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shell;
using System.Windows.Threading;
using Path = System.Windows.Shapes.Path;

namespace SwiftClean
{
    internal sealed class CrystalParticle
    {
        public string CandidateId;
        public SwiftGrade Grade;
        public bool IsSelected;
        public double BaseX;
        public double BaseY;
        public double OrbitR;
        public double Angle;
        public double Speed;
        public double Size;
        public double Phase;
        public double Highlight;
    }

    internal sealed class DetonationSpark
    {
        public double X;
        public double Y;
        public double VX;
        public double VY;
        public double TargetX;
        public double TargetY;
        public bool IsImploding;
        public double Size;
        public double Life;
        public double Decay;
        public Color SparkColor;
    }

    /// <summary>
    /// 60fps DirectX 绯红黑曜动态粉碎引擎舱 (置于右上主操作区，呼应黑灰红极简美学)
    /// </summary>
    public sealed class KineticCrimsonChamber : FrameworkElement
    {
        private readonly List<CrystalParticle> _crystals = new List<CrystalParticle>();
        private readonly List<DetonationSpark> _sparks = new List<DetonationSpark>();
        private readonly Random _rng = new Random(20261126);

        private DateTime _lastTick = DateTime.UtcNow;
        private double _elapsedSec;
        private string _hoveredCandidateId;
        private double _holdProgress;
        private double _shockwave = -1.0;
        private string _statusTitle = "动态粉碎引擎就绪";
        private string _statusSub = "悬停列表共振 · 按住下方红键蓄力解离";
        private bool _isRenderingHooked;

        private static readonly Color ColCrimson = Color.FromRgb(0xEF, 0x3B, 0x39);
        private static readonly Color ColEmber = Color.FromRgb(0xFB, 0x71, 0x85);
        private static readonly Color ColAmber = Color.FromRgb(0xF5, 0x9E, 0x0B);
        private static readonly Color ColPearl = Color.FromRgb(0xE4, 0xE4, 0xE7);
        private static readonly Color ColSlate = Color.FromRgb(0x52, 0x52, 0x5B);

        public KineticCrimsonChamber()
        {
            Height = 72;
            SnapsToDevicePixels = true;
            IsHitTestVisible = false;
            Loaded += OnLoaded;
            Unloaded += OnUnloaded;
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            if (!_isRenderingHooked)
            {
                _lastTick = DateTime.UtcNow;
                CompositionTarget.Rendering += OnFrameRender;
                _isRenderingHooked = true;
            }
        }

        private void OnUnloaded(object sender, RoutedEventArgs e)
        {
            if (_isRenderingHooked)
            {
                CompositionTarget.Rendering -= OnFrameRender;
                _isRenderingHooked = false;
            }
        }

        public void SetHoveredCandidate(string candidateId)
        {
            _hoveredCandidateId = candidateId;
        }

        public void SetHoldProgress(double progress, long targetBytes)
        {
            _holdProgress = Math.Max(0.0, Math.Min(1.0, progress));
            if (_holdProgress > 0.01)
            {
                _statusTitle = string.Format("激光向心坍缩蓄力  {0}%", (int)Math.Round(_holdProgress * 100.0));
                _statusSub = "松手即刻中止 · 满蓄力触发粒子粉碎";
            }
            else
            {
                _statusTitle = targetBytes > 0 ? ("待粉碎簇  " + ByteFormatter.Format(targetBytes)) : "当前无待粉碎勾选项";
                _statusSub = "按住红键 0.8s 触发安全解离";
            }
            InvalidateVisual();
        }

        public void SyncCandidates(IList<ScanCandidate> candidates, long selectedBytes)
        {
            _crystals.Clear();
            if (candidates == null) return;

            long totalWeight = 0;
            List<ScanCandidate> active = new List<ScanCandidate>();
            for (int i = 0; i < candidates.Count; i++)
            {
                ScanCandidate c = candidates[i];
                if (!c.IsExecuted && !c.IsLocked)
                {
                    active.Add(c);
                    totalWeight += Math.Max(262144L, c.EstimatedSaveBytes);
                }
            }

            int idx = 0;
            for (int i = 0; i < active.Count; i++)
            {
                ScanCandidate c = active[i];
                long w = Math.Max(262144L, c.EstimatedSaveBytes);
                int count = totalWeight > 0 ? Math.Max(4, (int)Math.Round((double)w / (double)totalWeight * 68.0)) : 5;

                for (int k = 0; k < count && _crystals.Count < 76; k++)
                {
                    CrystalParticle p = new CrystalParticle();
                    p.CandidateId = c.Id;
                    p.Grade = c.Score.Grade;
                    p.IsSelected = c.IsChecked;
                    p.BaseX = 0.08 + ((double)((idx * 37 + k * 13) % 84) / 100.0);
                    p.BaseY = 0.22 + ((double)((idx * 19 + k * 29) % 56) / 100.0);
                    p.OrbitR = 4.5 + (k % 4) * 3.2;
                    p.Angle = ((idx + k) * 2.39996) % (Math.PI * 2.0);
                    p.Speed = ((k % 2 == 0) ? 1.0 : -1.0) * (0.8 + (k % 5) * 0.22);
                    p.Size = c.Score.Grade == SwiftGrade.S ? 5.2 : (c.Score.Grade == SwiftGrade.A ? 4.4 : 3.8);
                    p.Phase = (idx + k) * 0.71;
                    p.Highlight = c.IsChecked ? 0.9 : 0.28;
                    _crystals.Add(p);
                    idx++;
                }
            }

            _statusTitle = selectedBytes > 0 ? ("待释放  " + ByteFormatter.Format(selectedBytes)) : "未勾选";
            _statusSub = "";
            InvalidateVisual();
        }

        public void TriggerDetonation(long reclaimedBytes)
        {
            double w = ActualWidth > 20 ? ActualWidth : 284;
            double h = ActualHeight > 20 ? ActualHeight : 72;
            double cx = w * 0.76;
            double cy = h * 0.5;

            _shockwave = 0.01;
            for (int i = 0; i < 190; i++)
            {
                double ang = _rng.NextDouble() * Math.PI * 2.0;
                double spd = 1.8 + _rng.NextDouble() * 6.4;
                DetonationSpark sp = new DetonationSpark();
                sp.X = cx + (_rng.NextDouble() - 0.5) * 18.0;
                sp.Y = cy + (_rng.NextDouble() - 0.5) * 14.0;
                sp.VX = Math.Cos(ang) * spd - 1.2;
                sp.VY = Math.Sin(ang) * (spd * 0.68);
                sp.IsImploding = false;
                sp.Size = 2.2 + _rng.NextDouble() * 3.8;
                sp.Life = 1.0;
                sp.Decay = 0.016 + _rng.NextDouble() * 0.016;
                int pick = i % 4;
                sp.SparkColor = pick == 0 ? ColCrimson : (pick == 1 ? ColEmber : (pick == 2 ? ColPearl : ColAmber));
                _sparks.Add(sp);
            }

            _statusTitle = "粉碎完成  +" + ByteFormatter.Format(reclaimedBytes);
            _statusSub = "活跃句柄已自动避让 · 空间已即时回收";
            InvalidateVisual();
        }

        public void TriggerImplosionRestore(long restoredBytes)
        {
            double w = ActualWidth > 20 ? ActualWidth : 284;
            double h = ActualHeight > 20 ? ActualHeight : 72;
            double cx = w * 0.76;
            double cy = h * 0.5;

            _shockwave = 0.12;
            for (int i = 0; i < 84; i++)
            {
                double ang = (double)i / 84.0 * Math.PI * 2.0;
                DetonationSpark sp = new DetonationSpark();
                sp.X = cx + Math.Cos(ang) * 95.0;
                sp.Y = cy + Math.Sin(ang) * 34.0;
                sp.TargetX = cx + Math.Cos(ang) * 12.0;
                sp.TargetY = cy + Math.Sin(ang) * 8.0;
                sp.IsImploding = true;
                sp.Size = 3.0;
                sp.Life = 1.0;
                sp.Decay = 0.03;
                sp.SparkColor = (i % 2 == 0) ? ColPearl : ColCrimson;
                _sparks.Add(sp);
            }

            _statusTitle = "已原路撤回  " + ByteFormatter.Format(restoredBytes);
            _statusSub = "跨盘后悔舱文件与原始时间戳已完整归位";
            InvalidateVisual();
        }

        public void StepSimulationForCapture(double seconds)
        {
            int steps = Math.Max(1, (int)(seconds / 0.016));
            for (int i = 0; i < steps; i++)
                AdvancePhysics(0.016);
            InvalidateVisual();
        }

        private void OnFrameRender(object sender, EventArgs e)
        {
            if (MainWindow.IsWindowMoving)
            {
                _lastTick = DateTime.UtcNow;
                return;
            }
            DateTime now = DateTime.UtcNow;
            double dt = (now - _lastTick).TotalSeconds;
            _lastTick = now;
            if (dt <= 0.0 || dt > 0.1) dt = 0.016;
            AdvancePhysics(dt);
            InvalidateVisual();
        }

        private void AdvancePhysics(double dt)
        {
            _elapsedSec += dt;
            double boost = 1.0 + _holdProgress * 4.5;

            for (int i = 0; i < _crystals.Count; i++)
            {
                CrystalParticle p = _crystals[i];
                p.Angle += p.Speed * boost * dt;
                double targetHi = !string.IsNullOrEmpty(_hoveredCandidateId)
                    ? (p.CandidateId == _hoveredCandidateId ? 1.0 : 0.15)
                    : (p.IsSelected ? 0.90 : 0.25);
                p.Highlight += (targetHi - p.Highlight) * Math.Min(1.0, dt * 12.0);
            }

            if (_shockwave >= 0.0)
            {
                _shockwave += dt * 1.9;
                if (_shockwave > 1.0) _shockwave = -1.0;
            }

            for (int i = _sparks.Count - 1; i >= 0; i--)
            {
                DetonationSpark s = _sparks[i];
                if (s.IsImploding)
                {
                    s.X += (s.TargetX - s.X) * 0.18;
                    s.Y += (s.TargetY - s.Y) * 0.18;
                }
                else
                {
                    s.X += s.VX;
                    s.Y += s.VY;
                    s.VX *= 0.95;
                    s.VY = s.VY * 0.95 + 0.03;
                }
                s.Life -= s.Decay;
                if (s.Life <= 0.02)
                    _sparks.RemoveAt(i);
            }
        }

        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth > 20 ? ActualWidth : 284;
            double h = ActualHeight > 20 ? ActualHeight : 72;

            Rect bgRect = new Rect(0, 0, w, h);
            SolidColorBrush bgBrush = new SolidColorBrush(Color.FromRgb(0x16, 0x16, 0x1A));
            dc.DrawRoundedRectangle(bgBrush, null, bgRect, 14, 14);

            dc.PushClip(new RectangleGeometry(bgRect, 14, 14));

            double orbCx = w - 46.0;
            double orbCy = h * 0.5;

            // 右侧绯红能量微光晕
            RadialGradientBrush glow = new RadialGradientBrush(
                Color.FromArgb((byte)(42 + (int)(_holdProgress * 95)), 0xEF, 0x3B, 0x39),
                Color.FromArgb(0, 0xEF, 0x3B, 0x39));
            dc.DrawEllipse(glow, null, new Point(orbCx, orbCy), 58, 44);

            // 绘制数据晶体流
            for (int i = 0; i < _crystals.Count; i++)
            {
                CrystalParticle p = _crystals[i];
                double rawX = 16.0 + p.BaseX * (w - 32.0) + Math.Cos(p.Angle) * p.OrbitR;
                double rawY = p.BaseY * h + Math.Sin(p.Angle + p.Phase) * (p.OrbitR * 0.55);

                double pull = p.IsSelected ? _holdProgress : (_holdProgress * 0.15);
                double x = rawX + (orbCx - rawX) * (pull * 0.88);
                double y = rawY + (orbCy - rawY) * (pull * 0.88);

                if (p.IsSelected && _holdProgress > 0.02)
                {
                    x += Math.Sin(_elapsedSec * 50.0 + i) * _holdProgress * 1.6;
                    y += Math.Cos(_elapsedSec * 54.0 + i) * _holdProgress * 1.6;
                }

                Color baseCol = p.Grade == SwiftGrade.S ? ColCrimson
                    : (p.Grade == SwiftGrade.A ? ColPearl : ColAmber);
                byte alpha = (byte)Math.Max(26, Math.Min(245, (int)(p.Highlight * 225.0)));
                double sz = p.Size * (p.Highlight > 0.95 ? 1.32 : 1.0);

                SolidColorBrush cb = new SolidColorBrush(Color.FromArgb(alpha, baseCol.R, baseCol.G, baseCol.B));
                double r = sz * 0.52;
                if (alpha > 110)
                {
                    byte haloA = (byte)(alpha * 0.24);
                    SolidColorBrush hb = new SolidColorBrush(Color.FromArgb(haloA, baseCol.R, baseCol.G, baseCol.B));
                    dc.DrawEllipse(hb, null, new Point(x, y), r * 1.95, r * 1.95);
                }
                dc.DrawEllipse(cb, null, new Point(x, y), r, r);
            }

            // 右侧精密绯红蓄力环
            Pen ringTrack = new Pen(new SolidColorBrush(Color.FromArgb(90, 0x3F, 0x3F, 0x46)), 2.2);
            dc.DrawEllipse(null, ringTrack, new Point(orbCx, orbCy), 21, 21);

            if (_holdProgress > 0.01)
            {
                StreamGeometry arc = BuildArc(new Point(orbCx, orbCy), 21, -90.0, _holdProgress * 359.5);
                Pen laserPen = new Pen(new SolidColorBrush(ColCrimson), 2.8);
                laserPen.StartLineCap = PenLineCap.Round;
                laserPen.EndLineCap = PenLineCap.Round;
                dc.DrawGeometry(null, laserPen, arc);
            }

            // 核心奇点
            double coreR = 5.0 + Math.Sin(_elapsedSec * 3.5) * 0.8 + _holdProgress * 4.2;
            dc.DrawEllipse(new SolidColorBrush(ColCrimson), null, new Point(orbCx, orbCy), coreR, coreR);

            // 冲击波与圆形发光爆炸粒子
            if (_shockwave >= 0.0 && _shockwave <= 1.0)
            {
                byte swA = (byte)((1.0 - _shockwave) * 210);
                Pen swPen = new Pen(new SolidColorBrush(Color.FromArgb(swA, 0xEF, 0x3B, 0x39)), 2.2);
                dc.DrawEllipse(null, swPen, new Point(orbCx, orbCy), 12 + _shockwave * 95.0, 12 + _shockwave * 48.0);
            }

            for (int i = 0; i < _sparks.Count; i++)
            {
                DetonationSpark s = _sparks[i];
                byte sa = (byte)Math.Max(0, Math.Min(255, (int)(s.Life * 255.0)));
                double sr = s.Size * 0.56;
                byte glowA = (byte)(sa * 0.28);
                if (glowA > 4)
                {
                    SolidColorBrush gb = new SolidColorBrush(Color.FromArgb(glowA, s.SparkColor.R, s.SparkColor.G, s.SparkColor.B));
                    dc.DrawEllipse(gb, null, new Point(s.X, s.Y), sr * 2.1, sr * 2.1);
                }
                SolidColorBrush sb = new SolidColorBrush(Color.FromArgb(sa, s.SparkColor.R, s.SparkColor.G, s.SparkColor.B));
                dc.DrawEllipse(sb, null, new Point(s.X, s.Y), sr, sr);
            }

            // 左侧半透明可读衬底保证文字锐利
            LinearGradientBrush textMask = new LinearGradientBrush(
                Color.FromArgb(228, 0x16, 0x16, 0x1A),
                Color.FromArgb(0, 0x16, 0x16, 0x1A),
                new Point(0.0, 0.5),
                new Point(0.78, 0.5));
            dc.DrawRectangle(textMask, null, new Rect(0, 0, w * 0.78, h));

            Typeface tfBold = new Typeface(new FontFamily("Segoe UI, Microsoft YaHei UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
            Typeface tfReg = new Typeface(new FontFamily("Segoe UI, Microsoft YaHei UI"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);

            FormattedText ftTitle = new FormattedText(
                _statusTitle,
                System.Globalization.CultureInfo.CurrentCulture,
                FlowDirection.LeftToRight,
                tfBold,
                12.5,
                new SolidColorBrush(Color.FromRgb(0xFA, 0xFA, 0xFA)));
            dc.DrawText(ftTitle, new Point(16, 17));

            FormattedText ftSub = new FormattedText(
                _statusSub,
                System.Globalization.CultureInfo.CurrentCulture,
                FlowDirection.LeftToRight,
                tfReg,
                10.8,
                new SolidColorBrush(Color.FromRgb(0xA1, 0xA1, 0xAA)));
            dc.DrawText(ftSub, new Point(16, 38));

            dc.Pop();
        }

        private static StreamGeometry BuildArc(Point center, double radius, double startDeg, double sweepDeg)
        {
            StreamGeometry geom = new StreamGeometry();
            using (StreamGeometryContext ctx = geom.Open())
            {
                double sRad = startDeg * Math.PI / 180.0;
                double eRad = (startDeg + sweepDeg) * Math.PI / 180.0;
                Point p0 = new Point(center.X + Math.Cos(sRad) * radius, center.Y + Math.Sin(sRad) * radius);
                Point p1 = new Point(center.X + Math.Cos(eRad) * radius, center.Y + Math.Sin(eRad) * radius);
                ctx.BeginFigure(p0, false, false);
                ctx.ArcTo(p1, new Size(radius, radius), 0.0, sweepDeg > 180.0, SweepDirection.Clockwise, true, false);
            }
            geom.Freeze();
            return geom;
        }
    }

    internal sealed class FullScreenBurstOrb
    {
        public double X;
        public double Y;
        public double Vx;
        public double Vy;
        public double Radius;
        public double Life;
        public double Decay;
        public Color OrbColor;
    }

    /// <summary>
    /// 全窗口跨三层（黑轨 / 暖灰舱 / 纯白纸面）彩色圆形粒子烟花覆盖层：
    /// 松开粉碎按钮瞬间，以右上角粒子舱矩形正中心为震源，向整个 1120×720 软件界面放射炸散！
    /// </summary>
    public sealed class FullWindowParticleOverlay : FrameworkElement
    {
        private readonly List<FullScreenBurstOrb> _orbs = new List<FullScreenBurstOrb>();
        private readonly Random _rng = new Random(202604);
        private bool _loopHooked;
        private DateTime _lastTick = DateTime.UtcNow;
        private Point _epicenter = new Point(880, 140);
        private double _waveProgress = -1.0;

        private static readonly Color[] BurstPalette = new Color[]
        {
            Color.FromRgb(0xEF, 0x3B, 0x39), // 品牌绯红 Crimson
            Color.FromRgb(0xFF, 0x6B, 0x4A), // 丝带珊瑚橙 Coral
            Color.FromRgb(0xFB, 0xBF, 0x24), // 琥珀流金 Amber Gold
            Color.FromRgb(0xFB, 0x71, 0x85), // 霓虹玫粉 Rose
            Color.FromRgb(0x8B, 0x5C, 0xF6), // 丝带星云紫 Violet
            Color.FromRgb(0x38, 0xBD, 0xF8), // 丝带冰川蓝 Sky Cobalt
            Color.FromRgb(0x34, 0xD3, 0x99), // 翡翠翠绿 Emerald
            Color.FromRgb(0xFF, 0xFF, 0xFF)  // 纯白星芒 Pearl
        };

        public FullWindowParticleOverlay()
        {
            IsHitTestVisible = false;
            SnapsToDevicePixels = true;
            Unloaded += delegate { DetachLoop(); };
        }

        public void TriggerFullScreenBurst(Point epicenter)
        {
            _epicenter = epicenter;
            _waveProgress = 0.0;
            _orbs.Clear();

            int totalOrbs = 310;
            for (int i = 0; i < totalOrbs; i++)
            {
                // 以右上角粒子舱矩形正中心为震源，360° 向全界面炸散，高初速星群直接横跨白纸层、暖灰舱直达最左侧黑轨！
                double ang;
                if (i % 3 == 0)
                {
                    // 强化向左、左下、左上扇区远射，确保整个 1120×720 界面均匀绚丽绽放
                    ang = Math.PI * (0.55 + _rng.NextDouble() * 0.95);
                }
                else
                {
                    ang = _rng.NextDouble() * Math.PI * 2.0;
                }

                int tier = i % 4;
                double speed;
                if (tier == 0)
                    speed = 1350.0 + _rng.NextDouble() * 1150.0; // 极速跨屏星芒 (直达左侧黑轨与底边)
                else if (tier == 1)
                    speed = 780.0 + _rng.NextDouble() * 680.0;   // 中远层覆盖暖灰总览舱与清单区
                else
                    speed = 220.0 + _rng.NextDouble() * 560.0;   // 核心近景璀璨粒子团

                FullScreenBurstOrb orb = new FullScreenBurstOrb();
                orb.X = epicenter.X + (_rng.NextDouble() - 0.5) * 48.0;
                orb.Y = epicenter.Y + (_rng.NextDouble() - 0.5) * 20.0;
                orb.Vx = Math.Cos(ang) * speed;
                orb.Vy = Math.Sin(ang) * speed - 24.0;
                orb.Radius = 2.2 + _rng.NextDouble() * 4.8;
                orb.Life = 1.0;
                orb.Decay = 0.48 + _rng.NextDouble() * 0.46;
                orb.OrbColor = BurstPalette[i % BurstPalette.Length];
                _orbs.Add(orb);
            }

            AttachLoop();
            InvalidateVisual();
        }

        public void StepBurstForCapture(double seconds)
        {
            DetachLoop();
            int steps = Math.Max(1, (int)(seconds / 0.016));
            for (int i = 0; i < steps; i++)
                StepPhysics(0.016);
            InvalidateVisual();
        }

        private void AttachLoop()
        {
            if (!_loopHooked)
            {
                _lastTick = DateTime.UtcNow;
                CompositionTarget.Rendering += OnRenderTick;
                _loopHooked = true;
            }
        }

        private void DetachLoop()
        {
            if (_loopHooked)
            {
                CompositionTarget.Rendering -= OnRenderTick;
                _loopHooked = false;
            }
        }

        private void OnRenderTick(object sender, EventArgs e)
        {
            DateTime now = DateTime.UtcNow;
            double dt = (now - _lastTick).TotalSeconds;
            _lastTick = now;
            if (dt <= 0.0 || dt > 0.08) dt = 0.016;

            StepPhysics(dt);
            InvalidateVisual();

            if (_orbs.Count == 0 && _waveProgress < 0.0)
                DetachLoop();
        }

        private void StepPhysics(double dt)
        {
            if (_waveProgress >= 0.0)
            {
                _waveProgress += dt * 1.45;
                if (_waveProgress > 1.0)
                    _waveProgress = -1.0;
            }

            double drag = Math.Pow(0.68, dt);
            for (int i = _orbs.Count - 1; i >= 0; i--)
            {
                FullScreenBurstOrb o = _orbs[i];
                o.X += o.Vx * dt;
                o.Y += o.Vy * dt;
                o.Vx *= drag;
                o.Vy = o.Vy * drag + 165.0 * dt;
                o.Life -= o.Decay * dt;
                if (o.Life <= 0.0)
                    _orbs.RemoveAt(i);
            }
        }

        protected override void OnRender(DrawingContext dc)
        {
            if (_orbs.Count == 0 && _waveProgress < 0.0)
                return;

            double w = ActualWidth > 10 ? ActualWidth : 1096;
            double h = ActualHeight > 10 ? ActualHeight : 696;
            StreamGeometry clip = new StreamGeometry();
            using (StreamGeometryContext ctx = clip.Open())
            {
                // 与主窗口 24px 圆角对齐裁剪，粒子在窗体圆角内全屏绚丽绽放
                ctx.BeginFigure(new Point(24, 0), true, true);
                ctx.LineTo(new Point(w - 24, 0), true, false);
                ctx.ArcTo(new Point(w, 24), new Size(24, 24), 0, false, SweepDirection.Clockwise, true, false);
                ctx.LineTo(new Point(w, h - 24), true, false);
                ctx.ArcTo(new Point(w - 24, h), new Size(24, 24), 0, false, SweepDirection.Clockwise, true, false);
                ctx.LineTo(new Point(24, h), true, false);
                ctx.ArcTo(new Point(0, h - 24), new Size(24, 24), 0, false, SweepDirection.Clockwise, true, false);
                ctx.LineTo(new Point(0, 24), true, false);
                ctx.ArcTo(new Point(24, 0), new Size(24, 24), 0, false, SweepDirection.Clockwise, true, false);
            }
            clip.Freeze();
            dc.PushClip(clip);

            if (_waveProgress >= 0.0 && _waveProgress <= 1.0)
            {
                // 震源柔和光晕与双色扩散全屏光环
                if (_waveProgress < 0.45)
                {
                    byte flashA = (byte)((1.0 - _waveProgress / 0.45) * 95.0);
                    RadialGradientBrush flash = new RadialGradientBrush(
                        Color.FromArgb(flashA, 0xFF, 0x7A, 0x59),
                        Color.FromArgb(0, 0xEF, 0x3B, 0x39));
                    dc.DrawEllipse(flash, null, _epicenter, 40 + _waveProgress * 360.0, 40 + _waveProgress * 360.0);
                }

                byte w1A = (byte)((1.0 - _waveProgress) * 195.0);
                Pen ring1 = new Pen(new SolidColorBrush(Color.FromArgb(w1A, 0xEF, 0x3B, 0x39)), 2.6);
                double r1 = 36.0 + _waveProgress * 1120.0;
                dc.DrawEllipse(null, ring1, _epicenter, r1, r1);

                if (_waveProgress > 0.06)
                {
                    double p2 = (_waveProgress - 0.06) / 0.94;
                    byte w2A = (byte)((1.0 - p2) * 155.0);
                    Pen ring2 = new Pen(new SolidColorBrush(Color.FromArgb(w2A, 0x38, 0xBD, 0xF8)), 1.9);
                    double r2 = 24.0 + p2 * 880.0;
                    dc.DrawEllipse(null, ring2, _epicenter, r2, r2);
                }
            }

            for (int i = 0; i < _orbs.Count; i++)
            {
                FullScreenBurstOrb o = _orbs[i];
                if (o.X < -20 || o.X > w + 20 || o.Y < -20 || o.Y > h + 20)
                    continue;

                double smoothAlpha = Math.Min(1.0, o.Life * 1.18);
                byte coreA = (byte)Math.Max(0, Math.Min(255, (int)(smoothAlpha * 255.0)));
                byte haloA = (byte)Math.Max(0, Math.Min(255, (int)(smoothAlpha * 76.0)));

                Point pt = new Point(o.X, o.Y);
                if (haloA > 4)
                {
                    SolidColorBrush haloBrush = new SolidColorBrush(Color.FromArgb(haloA, o.OrbColor.R, o.OrbColor.G, o.OrbColor.B));
                    dc.DrawEllipse(haloBrush, null, pt, o.Radius * 2.35, o.Radius * 2.35);
                }

                SolidColorBrush coreBrush = new SolidColorBrush(Color.FromArgb(coreA, o.OrbColor.R, o.OrbColor.G, o.OrbColor.B));
                dc.DrawEllipse(coreBrush, null, pt, o.Radius, o.Radius);

                if (o.Radius >= 3.8 && coreA > 150)
                {
                    SolidColorBrush specBrush = new SolidColorBrush(Color.FromArgb((byte)(coreA * 0.72), 255, 255, 255));
                    dc.DrawEllipse(specBrush, null, new Point(o.X - o.Radius * 0.24, o.Y - o.Radius * 0.24), o.Radius * 0.34, o.Radius * 0.34);
                }
            }

            dc.Pop();
        }
    }

    /// <summary>
    /// v7.2 左侧总览底部「圆形彩色粒子涡流扫描球按钮」：
    /// - 静息态：38 枚多彩微粒（绯红/珍珠白/琥珀金/丝带青/玫瑰粉/星云紫）在曜石黑圆球舱内轻盈游弋；
    /// - 扫描态：点击后球体边缘能量双弧与全舱彩色微粒同步进入高速顺时针（Clockwise）涡流旋转并拉出流光彗尾，直至扫描结束平滑减速归位。
    /// </summary>
    public sealed class KineticScanOrbButton : FrameworkElement
    {
        private sealed class SwimParticle
        {
            public double Angle;
            public double BaseRadius;
            public double VortexRadius;
            public double DriftSpeed;
            public double BobFreq;
            public double BobPhase;
            public double DotRadius;
            public Color ColorVal;
        }

        private readonly List<SwimParticle> _particles = new List<SwimParticle>();
        private readonly Stopwatch _clock = new Stopwatch();
        private double _lastSec;
        private double _time;
        private bool _loopActive;
        private bool _isScanning;
        private bool _isHovered;
        private double _spinBlend;      // 0 = 静息轻盈游动, 1 = 高速顺时针涡流旋转
        private double _ringDeg;        // 外圈顺时针旋转角度（度）
        private double _completePulse;  // 扫描结束瞬间的扩散柔光环

        private static readonly Typeface OrbTypeface = new Typeface(
            new FontFamily("Segoe UI Variable Text, Segoe UI, Microsoft YaHei UI"),
            FontStyles.Normal,
            FontWeights.SemiBold,
            FontStretches.Normal);

        private static readonly Typeface OrbSubTypeface = new Typeface(
            new FontFamily("Segoe UI Variable Text, Segoe UI, Microsoft YaHei UI"),
            FontStyles.Normal,
            FontWeights.Normal,
            FontStretches.Normal);

        public event EventHandler ScanRequested;

        public KineticScanOrbButton()
        {
            Width = 116;
            Height = 116;
            Cursor = Cursors.Hand;
            SnapsToDevicePixels = true;
            SeedParticles();

            Loaded += OnLoaded;
            Unloaded += OnUnloaded;
            MouseEnter += delegate { _isHovered = true; InvalidateVisual(); };
            MouseLeave += delegate { _isHovered = false; InvalidateVisual(); };
            MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                if (!_isScanning && ScanRequested != null)
                {
                    ScanRequested(this, EventArgs.Empty);
                }
            };
        }

        private void SeedParticles()
        {
            _particles.Clear();
            Color[] palette = new Color[]
            {
                Color.FromRgb(0xEF, 0x3B, 0x39), // 绯红主色
                Color.FromRgb(0xFA, 0xFA, 0xFA), // 珍珠纯白
                Color.FromRgb(0xFB, 0xBF, 0x24), // 暖琥珀金
                Color.FromRgb(0x38, 0xBD, 0xF8), // 品牌丝带青蓝
                Color.FromRgb(0xFB, 0x71, 0x85), // 珊瑚玫粉
                Color.FromRgb(0xC0, 0x84, 0xFC)  // 柔光紫晶
            };

            Random rng = new Random(7209);
            const int count = 38;
            for (int i = 0; i < count; i++)
            {
                SwimParticle p = new SwimParticle();
                p.Angle = (Math.PI * 2.0 * i / count) + (rng.NextDouble() - 0.5) * 0.24;
                p.BaseRadius = 24.0 + rng.NextDouble() * 21.5;
                p.VortexRadius = 23.5 + (i % 6) * 4.1 + rng.NextDouble() * 1.4;
                p.DriftSpeed = 0.34 + rng.NextDouble() * 0.42;
                p.BobFreq = 1.15 + rng.NextDouble() * 1.65;
                p.BobPhase = rng.NextDouble() * Math.PI * 2.0;
                p.DotRadius = 1.75 + rng.NextDouble() * 1.95;
                p.ColorVal = palette[i % palette.Length];
                _particles.Add(p);
            }
        }

        public void SetScanning(bool scanning)
        {
            if (_isScanning && !scanning)
            {
                _completePulse = 1.0;
            }
            _isScanning = scanning;
            InvalidateVisual();
        }

        public void StepSimulationForCapture(double seconds, bool forceScanningState)
        {
            _isScanning = forceScanningState;
            if (forceScanningState)
            {
                _spinBlend = 1.0;
            }
            const double step = 1.0 / 60.0;
            double acc = 0.0;
            while (acc < seconds)
            {
                AdvancePhysics(step);
                acc += step;
            }
            InvalidateVisual();
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            if (!_loopActive)
            {
                _clock.Start();
                _lastSec = _clock.Elapsed.TotalSeconds;
                CompositionTarget.Rendering += OnFrameTick;
                _loopActive = true;
            }
        }

        private void OnUnloaded(object sender, RoutedEventArgs e)
        {
            if (_loopActive)
            {
                CompositionTarget.Rendering -= OnFrameTick;
                _loopActive = false;
            }
        }

        private void OnFrameTick(object sender, EventArgs e)
        {
            if (MainWindow.IsWindowMoving)
            {
                _lastSec = _clock.Elapsed.TotalSeconds;
                return;
            }
            double now = _clock.Elapsed.TotalSeconds;
            double dt = now - _lastSec;
            _lastSec = now;
            if (dt <= 0.0 || dt > 0.1) dt = 0.016;
            AdvancePhysics(dt);
            InvalidateVisual();
        }

        private void AdvancePhysics(double dt)
        {
            _time += dt;

            double targetBlend = _isScanning ? 1.0 : 0.0;
            double blendRate = _isScanning ? 8.5 : 3.4;
            _spinBlend += (targetBlend - _spinBlend) * Math.Min(1.0, dt * blendRate);
            if (_spinBlend < 0.002 && !_isScanning) _spinBlend = 0.0;
            if (_spinBlend > 0.998 && _isScanning) _spinBlend = 1.0;

            if (_completePulse > 0.0)
            {
                _completePulse = Math.Max(0.0, _completePulse - dt * 1.9);
            }

            // WPF 屏幕坐标系 (+X 向右, +Y 向下) 中，角度正向递增 (+dTheta) 严格对应顺时针旋转 (12点->3点->6点->9点)
            double hoverBoost = (_isHovered && !_isScanning) ? 1.75 : 1.0;
            double vortexOmega = 9.4; // 高速顺时针角速度 (rad/s ≈ 1.5 圈/秒)
            _ringDeg = (_ringDeg + dt * (28.0 * hoverBoost + _spinBlend * 520.0)) % 360.0;

            for (int i = 0; i < _particles.Count; i++)
            {
                SwimParticle p = _particles[i];
                double idleOmega = p.DriftSpeed * hoverBoost;
                double activeOmega = vortexOmega * (0.86 + (i % 5) * 0.07);
                double omega = idleOmega * (1.0 - _spinBlend) + activeOmega * _spinBlend;
                p.Angle += omega * dt;
                if (p.Angle > Math.PI * 200.0) p.Angle -= Math.PI * 200.0;
            }
        }

        private static StreamGeometry BuildClockwiseArc(Point center, double radius, double startDeg, double sweepDeg)
        {
            StreamGeometry geom = new StreamGeometry();
            if (sweepDeg <= 0.5 || radius <= 1.0)
            {
                geom.Freeze();
                return geom;
            }
            if (sweepDeg > 359.0) sweepDeg = 359.0;

            double startRad = startDeg * Math.PI / 180.0;
            double endRad = (startDeg + sweepDeg) * Math.PI / 180.0;
            Point p0 = new Point(center.X + Math.Cos(startRad) * radius, center.Y + Math.Sin(startRad) * radius);
            Point p1 = new Point(center.X + Math.Cos(endRad) * radius, center.Y + Math.Sin(endRad) * radius);

            using (StreamGeometryContext ctx = geom.Open())
            {
                ctx.BeginFigure(p0, false, false);
                ctx.ArcTo(p1, new Size(radius, radius), 0.0, sweepDeg > 180.0, SweepDirection.Clockwise, true, false);
            }
            geom.Freeze();
            return geom;
        }

        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth > 10 ? ActualWidth : Width;
            double h = ActualHeight > 10 ? ActualHeight : Height;
            Point c = new Point(w * 0.5, h * 0.5);
            const double sphereR = 50.0;

            // 1. 底部暖石面柔和投影与悬停/扫描态绯红呼吸光晕
            RadialGradientBrush shadowGrad = new RadialGradientBrush();
            shadowGrad.Center = new Point(0.5, 0.54);
            shadowGrad.GradientOrigin = new Point(0.5, 0.54);
            byte haloR = (_isScanning || _isHovered) ? (byte)0xEF : (byte)0x18;
            byte haloG = (_isScanning || _isHovered) ? (byte)0x3B : (byte)0x18;
            byte haloB = (_isScanning || _isHovered) ? (byte)0x39 : (byte)0x1C;
            byte haloAlpha = (byte)(36 + _spinBlend * 48 + (_isHovered ? 18 : 0));
            shadowGrad.GradientStops.Add(new GradientStop(Color.FromArgb(haloAlpha, haloR, haloG, haloB), 0.55));
            shadowGrad.GradientStops.Add(new GradientStop(Color.FromArgb(0, haloR, haloG, haloB), 1.0));
            shadowGrad.Freeze();
            dc.DrawEllipse(shadowGrad, null, new Point(c.X, c.Y + 2.0), sphereR + 8.0, sphereR + 8.0);

            // 2. 曜石黑球体底座
            RadialGradientBrush sphereBg = new RadialGradientBrush();
            sphereBg.Center = new Point(0.36, 0.30);
            sphereBg.GradientOrigin = new Point(0.36, 0.30);
            sphereBg.GradientStops.Add(new GradientStop(Color.FromRgb(0x28, 0x27, 0x30), 0.0));
            sphereBg.GradientStops.Add(new GradientStop(Color.FromRgb(0x14, 0x14, 0x18), 0.68));
            sphereBg.GradientStops.Add(new GradientStop(Color.FromRgb(0x27, 0x16, 0x19), 1.0));
            sphereBg.Freeze();

            Pen outerRimPen = new Pen(
                new SolidColorBrush(_isHovered || _spinBlend > 0.1
                    ? Color.FromArgb(210, 0xEF, 0x3B, 0x39)
                    : Color.FromRgb(0x36, 0x36, 0x3F)),
                1.4);
            dc.DrawEllipse(sphereBg, outerRimPen, c, sphereR, sphereR);

            // 3. 球体内部裁剪区：绘制顺时针旋转刻度环 + 多彩游动/涡流粒子
            EllipseGeometry clipCircle = new EllipseGeometry(c, sphereR - 1.2, sphereR - 1.2);
            clipCircle.Freeze();
            dc.PushClip(clipCircle);

            // 外层微光轨道细环与顺时针旋转刻度（让圆形按钮本身的顺时针旋转清晰可感）
            Pen trackPen = new Pen(new SolidColorBrush(Color.FromArgb(40, 255, 255, 255)), 0.8);
            dc.DrawEllipse(null, trackPen, c, 44.5, 44.5);

            byte tickAlpha = (byte)(38 + _spinBlend * 95);
            Pen tickPen = new Pen(new SolidColorBrush(Color.FromArgb(tickAlpha, 0xFA, 0xFA, 0xFA)), 1.15);
            for (int k = 0; k < 12; k++)
            {
                double deg = _ringDeg + k * 30.0;
                double rad = deg * Math.PI / 180.0;
                double rIn = (k % 3 == 0) ? 43.2 : 45.2;
                double rOut = 48.0;
                Point t0 = new Point(c.X + Math.Cos(rad) * rIn, c.Y + Math.Sin(rad) * rIn);
                Point t1 = new Point(c.X + Math.Cos(rad) * rOut, c.Y + Math.Sin(rad) * rOut);
                dc.DrawLine(tickPen, t0, t1);
            }

            // 扫描态高速顺时针双能量流光外弧（绯红 + 丝带青蓝）
            if (_spinBlend > 0.03 || _isHovered)
            {
                double arcOpacity = Math.Max(_spinBlend, _isHovered ? 0.38 : 0.0);
                Pen crimsonArcPen = new Pen(new SolidColorBrush(Color.FromArgb((byte)(230 * arcOpacity), 0xEF, 0x3B, 0x39)), 2.4);
                crimsonArcPen.StartLineCap = PenLineCap.Round;
                crimsonArcPen.EndLineCap = PenLineCap.Round;
                dc.DrawGeometry(null, crimsonArcPen, BuildClockwiseArc(c, 47.6, _ringDeg, 138.0));

                Pen cyanArcPen = new Pen(new SolidColorBrush(Color.FromArgb((byte)(205 * arcOpacity), 0x38, 0xBD, 0xF8)), 2.0);
                cyanArcPen.StartLineCap = PenLineCap.Round;
                cyanArcPen.EndLineCap = PenLineCap.Round;
                dc.DrawGeometry(null, cyanArcPen, BuildClockwiseArc(c, 47.6, _ringDeg + 185.0, 92.0));
            }

            // 38 枚彩色粒子：静息时有机游动，点击扫描时收束入顺时针涡流并拖曳流光彗尾
            for (int i = 0; i < _particles.Count; i++)
            {
                SwimParticle p = _particles[i];
                double idleBobR = Math.Sin(_time * p.BobFreq + p.BobPhase) * 4.2;
                double idleBobTan = Math.Cos(_time * p.BobFreq * 0.82 + p.BobPhase) * 0.14;

                double curR = (p.BaseRadius + idleBobR) * (1.0 - _spinBlend) + p.VortexRadius * _spinBlend;
                double curAng = p.Angle + idleBobTan * (1.0 - _spinBlend);

                Point pt = new Point(c.X + Math.Cos(curAng) * curR, c.Y + Math.Sin(curAng) * curR);

                // 高速顺时针旋转时绘制弯曲流光彗尾（位于当前粒子逆向角度后方，视觉呈现顺时针飞驰）
                if (_spinBlend > 0.08)
                {
                    double tailSweep = (12.0 + p.DotRadius * 6.5) * _spinBlend;
                    double headDeg = curAng * 180.0 / Math.PI;
                    Pen tailPen = new Pen(
                        new SolidColorBrush(Color.FromArgb((byte)(145 * _spinBlend), p.ColorVal.R, p.ColorVal.G, p.ColorVal.B)),
                        Math.Max(1.2, p.DotRadius * 0.88));
                    tailPen.StartLineCap = PenLineCap.Round;
                    tailPen.EndLineCap = PenLineCap.Round;
                    dc.DrawGeometry(null, tailPen, BuildClockwiseArc(c, curR, headDeg - tailSweep, tailSweep));
                }

                // 粒子柔光晕与核心高光点
                SolidColorBrush glowBr = new SolidColorBrush(Color.FromArgb(62, p.ColorVal.R, p.ColorVal.G, p.ColorVal.B));
                dc.DrawEllipse(glowBr, null, pt, p.DotRadius * 2.05, p.DotRadius * 2.05);

                SolidColorBrush coreBr = new SolidColorBrush(Color.FromArgb(238, p.ColorVal.R, p.ColorVal.G, p.ColorVal.B));
                dc.DrawEllipse(coreBr, null, pt, p.DotRadius, p.DotRadius);
            }

            // 扫描完成瞬间的柔光完成波纹
            if (_completePulse > 0.02)
            {
                double waveR = 22.0 + (1.0 - _completePulse) * 27.0;
                Pen wavePen = new Pen(new SolidColorBrush(Color.FromArgb((byte)(190 * _completePulse), 0x34, 0xD3, 0x99)), 2.0);
                dc.DrawEllipse(null, wavePen, c, waveR, waveR);
            }

            // 4. 中央微磨砂暗核护盾与高对比度扫描文案
            RadialGradientBrush coreVeil = new RadialGradientBrush();
            coreVeil.GradientStops.Add(new GradientStop(Color.FromArgb(228, 0x13, 0x13, 0x17), 0.0));
            coreVeil.GradientStops.Add(new GradientStop(Color.FromArgb(196, 0x13, 0x13, 0x17), 0.72));
            coreVeil.GradientStops.Add(new GradientStop(Color.FromArgb(0, 0x13, 0x13, 0x17), 1.0));
            coreVeil.Freeze();
            dc.DrawEllipse(coreVeil, null, c, 26.0, 26.0);

            string mainTxt = _isScanning ? "扫描中" : "扫描";
            Brush mainFg = _isScanning
                ? new SolidColorBrush(Color.FromRgb(0xFC, 0xA5, 0xA5))
                : Brushes.White;
            double mainFontSize = _isScanning ? 13.0 : 14.8;

            FormattedText ftMain = new FormattedText(
                mainTxt,
                CultureInfo.CurrentCulture,
                FlowDirection.LeftToRight,
                OrbTypeface,
                mainFontSize,
                mainFg);
            dc.DrawText(ftMain, new Point(c.X - ftMain.Width * 0.5, c.Y - ftMain.Height * 0.62 - 2.0));

            string subTxt = _isScanning ? "多线程检索" : "全盘体检";
            FormattedText ftSub = new FormattedText(
                subTxt,
                CultureInfo.CurrentCulture,
                FlowDirection.LeftToRight,
                OrbSubTypeface,
                9.2,
                new SolidColorBrush(_isScanning ? Color.FromRgb(0xE4, 0xE4, 0xE7) : Color.FromRgb(0xA1, 0xA1, 0xAA)));
            dc.DrawText(ftSub, new Point(c.X - ftSub.Width * 0.5, c.Y + 5.5));

            dc.Pop();
        }
    }

    public sealed class MainWindow : Window
    {
        private readonly CleanEngine _engine = new CleanEngine();
        private ExecutionScope _currentScope = ExecutionScope.LiveAuthorized;
        private ScanReport _currentReport;
        private ScanCandidate _selectedCandidate;
        private string _expandedCandidateId = "";
        private string _activeGradeFilter = "ALL";
        private string _activeQuadrantFilter = "";
        private string _searchKeyword = "";
        private string _activeNavPage = "CLEAN"; // CLEAN | RADAR | LAB | VAULT
        private string _labBannerStatus = "";
        private bool _useSafeVaultMode = true;
        private bool _hasSecondaryVaultDrive = true;
        private bool _isExecutingClean;
        private string _lastVaultManifestPath;
        private bool _isScanning;

        // Hold-to-shred (800ms)
        private const double HoldDurationMs = 800.0;
        private bool _isHoldingShred;
        private DateTime _holdStartUtc;
        private bool _holdLoopHooked;

        // Palette (灯野鹿 · 黑灰白红极简高定色板)
        private static readonly Brush BrRailBlack = Freeze(new SolidColorBrush(Color.FromRgb(0x0E, 0x0E, 0x11)));
        private static readonly Brush BrDarkCard = Freeze(new SolidColorBrush(Color.FromRgb(0x18, 0x18, 0x1C)));
        private static readonly Brush BrDarkCardHover = Freeze(new SolidColorBrush(Color.FromRgb(0x22, 0x22, 0x28)));
        private static readonly Brush BrWhiteCanvas = Freeze(new SolidColorBrush(Color.FromRgb(0xFF, 0xFF, 0xFF)));
        private static readonly Brush BrSoftGrey = Freeze(new SolidColorBrush(Color.FromRgb(0xF4, 0xF4, 0xF6)));
        private static readonly Brush BrDivider = Freeze(new SolidColorBrush(Color.FromRgb(0xEE, 0xEE, 0xF2)));
        private static readonly Brush BrInkPrimary = Freeze(new SolidColorBrush(Color.FromRgb(0x14, 0x14, 0x17)));
        private static readonly Brush BrInkSecondary = Freeze(new SolidColorBrush(Color.FromRgb(0x52, 0x52, 0x5B)));
        private static readonly Brush BrInkMuted = Freeze(new SolidColorBrush(Color.FromRgb(0x8E, 0x8E, 0x98)));
        private static readonly Brush BrCrimson = Freeze(new SolidColorBrush(Color.FromRgb(0xEF, 0x3B, 0x39)));
        private static readonly Brush BrCrimsonDark = Freeze(new SolidColorBrush(Color.FromRgb(0xBE, 0x12, 0x3C)));
        private static readonly Brush BrCrimsonSoft = Freeze(new SolidColorBrush(Color.FromRgb(0xFE, 0xE2, 0xE2)));
        private static readonly Brush BrAmberText = Freeze(new SolidColorBrush(Color.FromRgb(0xB4, 0x53, 0x09)));
        private static readonly Brush BrAmberSoft = Freeze(new SolidColorBrush(Color.FromRgb(0xFE, 0xF3, 0xC7)));

        // UI Controls
        private readonly List<Border> _navButtons = new List<Border>();
        private TextBlock _txtDriveFreeBig;
        private TextBlock _txtDriveUsedPct;
        private TextBlock _txtDriveMeta;
        private Border _barDriveFill;
        private Border _barDriveForecast;
        private readonly List<Border> _gradePills = new List<Border>();
        private readonly Border[] _quadTiles = new Border[4];
        private readonly TextBlock[] _quadValues = new TextBlock[4];
        private readonly TextBlock[] _quadCounts = new TextBlock[4];
        private KineticScanOrbButton _scanOrbBtn;

        private TextBox _searchBox;
        private Border _btnScopeLive;
        private Border _btnScopeSandbox;
        private TextBlock _txtScopeLive;
        private TextBlock _txtScopeSandbox;
        private Border _btnTopUpdatePill;
        private TextBlock _txtTopUpdatePill;
        private UpdateManifestInfo _pendingUpdateInfo;
        private bool _isUpdatingSelf;

        private TextBlock _txtHeroSelectedBig;
        private TextBlock _txtHeroSubCaption;
        private readonly Border[] _chartBars = new Border[7];
        private readonly TextBlock[] _chartVals = new TextBlock[7];

        private KineticCrimsonChamber _kineticChamber;
        private TextBlock _tabModeVault;
        private TextBlock _tabModeDirect;
        private Border _btnHoldCrimson;
        private Border _holdProgressFill;
        private TextBlock _txtHoldAction;
        private Border _btnUndoVault;
        private bool _isAutoRunningCrimson;

        private Border _demoLabProgressOuter;
        private Border _demoLabProgressFill;
        private TextBlock _demoLabProgressText;

        private TextBlock _txtCardSafeVal;
        private TextBlock _txtCardSafeSub;
        private TextBlock _txtCardCautiousVal;
        private TextBlock _txtCardCautiousSub;
        private TextBlock _txtCardLabVal;
        private TextBlock _txtCardLabSub;

        private TextBlock _txtWorkbenchHeader;
        private TextBlock _txtSelectedScoreBreakdown;
        private StackPanel _listHost;

        // v4.5 / v7.5: 品牌丝带 Logo、纸张式可拖拽第三层画布、DWM 硬件直通丝滑拖拽引擎
        public static volatile bool IsWindowMoving;
        private readonly bool _useNativeDwmFrame;
        private IntPtr _hwnd;

        [DllImport("user32.dll")]
        private static extern bool ReleaseCapture();

        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        private const int WM_NCLBUTTONDOWN = 0x00A1;
        private const int HTCAPTION = 2;
        private const int WM_ENTERSIZEMOVE = 0x0231;
        private const int WM_EXITSIZEMOVE = 0x0232;
        private const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
        private const int DWMWCP_ROUND = 2;

        private const double SheetMinLeft = 64.0;
        private const double SheetMaxLeft = 372.0;
        private Grid _layeredStage;
        private Border _stoneCoverVeil;
        private Border _whiteMainSheet;
        private Border _whiteSheetEdgeShadow;
        private Border _paperGripPill;
        private TextBlock _txtSheetTogglePill;
        private double _sheetLeftOffset = 372.0;
        private bool _isDraggingSheet;
        private bool _sheetDragMoved;
        private Point _sheetDragStartMouse;
        private double _sheetDragStartOffset;
        private DateTime _sheetAnimStartUtc;
        private double _sheetAnimFrom;
        private double _sheetAnimTo;
        private bool _sheetAnimHooked;

        private Image _brandLogoImg;
        private bool _useWhiteBrandLogo;
        private Border _railHoverBadge;
        private TextBlock _railHoverTitle;
        private TextBlock _railHoverDesc;
        private Border _clickDetailCard;
        private TextBlock _clickDetailTitle;
        private TextBlock _clickDetailBody;
        private FrameworkElement _activeClickDetailTarget;
        private FrameworkElement _demoLabFirstDescTarget;
        private string _demoLabFirstDescTitle;
        private string _demoLabFirstDescBody;
        private Border _aboutModalOverlay;
        private Border _btnAboutRail;
        private Border _manualModalOverlay;
        private Border _btnManualRail;
        private int _activeManualChapterIdx = 0;
        private readonly List<Border> _manualTocBorders = new List<Border>();
        private StackPanel _manualBodyHost;
        private FullWindowParticleOverlay _fullBurstOverlay;
        private int _radarSubTab; // 0 = 全盘大目录透视, 1 = 巨型与查重文件, 2 = 近7日增长追踪
        private Border _upperCleanHeroWrap;
        private Border _upperCleanTrioWrap;
        private Border _subPageCompactBar;
        private TextBlock _txtSubPageSummary;
        private Border _btnCancelScan;
        private Path _pathMaxRestoreIcon;

        public MainWindow() : this(ExecutionScope.LiveAuthorized, true)
        {
        }

        public MainWindow(bool unusedThemeCompat) : this(ExecutionScope.LiveAuthorized, true)
        {
        }

        public MainWindow(ExecutionScope initialScope, bool runInitialScanAsync)
        {
            _currentScope = initialScope;
            _useNativeDwmFrame = runInitialScanAsync;

            Title = "敏清 SwiftClean";
            BitmapSource brandIcon = LoadEmbeddedBrandLogo(false);
            if (brandIcon != null)
                Icon = brandIcon;

            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            WindowStyle = WindowStyle.None;
            ResizeMode = _useNativeDwmFrame ? ResizeMode.CanResize : ResizeMode.CanMinimize;

            if (_useNativeDwmFrame)
            {
                // v7.5 / v7.9 硬件级丝滑拖拽 + 笔记本高 DPI 工作区自适应防越界 + 自由缩放/最大化
                Rect wa = SystemParameters.WorkArea;
                double safeMaxW = Math.Max(960.0, wa.Width - 24.0);
                double safeMaxH = Math.Max(600.0, wa.Height - 24.0);
                Width = Math.Min(1092.0, safeMaxW);
                Height = Math.Min(692.0, safeMaxH);
                MinWidth = Math.Min(960.0, safeMaxW);
                MinHeight = Math.Min(600.0, safeMaxH);
                AllowsTransparency = false;
                Background = BrRailBlack;

                WindowChrome chrome = new WindowChrome
                {
                    CaptionHeight = 0,
                    ResizeBorderThickness = new Thickness(6),
                    GlassFrameThickness = new Thickness(-1),
                    CornerRadius = new CornerRadius(0),
                    UseAeroCaptionButtons = false
                };
                WindowChrome.SetWindowChrome(this, chrome);
                SourceInitialized += OnMainWindowSourceInitialized;
                StateChanged += delegate
                {
                    if (_pathMaxRestoreIcon != null)
                    {
                        _pathMaxRestoreIcon.Data = Geometry.Parse(
                            WindowState == WindowState.Maximized
                                ? "M 7,4.8 H 14.8 V 12.6 M 5,7.2 H 12.6 V 14.8 H 5 Z"
                                : "M 5.5,5.5 H 14.5 V 14.5 H 5.5 Z");
                    }
                };
            }
            else
            {
                Width = 1120;
                Height = 720;
                MinWidth = 1040;
                MinHeight = 660;
                AllowsTransparency = true;
                Background = Brushes.Transparent;
            }

            _engine.OnScanStageProgress = delegate(string stageText)
            {
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (_isScanning && _txtHeroSubCaption != null && !string.IsNullOrEmpty(stageText))
                        _txtHeroSubCaption.Text = stageText;
                }));
            };

            FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI, Microsoft YaHei UI");
            UseLayoutRounding = true;
            SnapsToDevicePixels = true;

            string initVaultRoot;
            long initVaultFree;
            string initVaultWhy;
            _hasSecondaryVaultDrive = CleanEngine.CheckCrossDriveVaultReadiness(_currentScope, null, 0L, out initVaultRoot, out initVaultFree, out initVaultWhy);
            if (!_hasSecondaryVaultDrive)
                _useSafeVaultMode = false;

            InjectMinimalScrollbarStyle();
            Content = BuildTriSurfaceShell();
            RefreshModeTabVisuals();

            // 全窗口任意留白处按住即可零延迟丝滑拖动（自动避让一切按钮、复选框、输入框、纸脊与滚动条）
            AddHandler(UIElement.MouseLeftButtonDownEvent, new MouseButtonEventHandler(OnWindowBlankMouseDown), false);

            KeyDown += delegate(object s, KeyEventArgs ke)
            {
                if (ke.Key == Key.Escape)
                {
                    if (_manualModalOverlay != null && _manualModalOverlay.Visibility == Visibility.Visible)
                    {
                        ShowManualModal(false);
                        ke.Handled = true;
                    }
                    else if (_aboutModalOverlay != null && _aboutModalOverlay.Visibility == Visibility.Visible)
                    {
                        ShowAboutModal(false);
                        ke.Handled = true;
                    }
                }
            };

            if (runInitialScanAsync)
            {
                Loaded += delegate
                {
                    TriggerScanAsync(_currentScope, false);
                    StartBackgroundUpdateProbeAsync(false);
                };
            }
        }

        private void OnMainWindowSourceInitialized(object sender, EventArgs e)
        {
            try
            {
                _hwnd = new WindowInteropHelper(this).Handle;
                if (_hwnd != IntPtr.Zero)
                {
                    // Windows 11 原生 DWM 硬件抗锯齿圆角 + 硬件窗口阴影（Windows 10 自动静默忽略返回码，由 GlassFrame 提供投影）
                    int roundPref = DWMWCP_ROUND;
                    try { DwmSetWindowAttribute(_hwnd, DWMWA_WINDOW_CORNER_PREFERENCE, ref roundPref, sizeof(int)); }
                    catch { }

                    HwndSource src = HwndSource.FromHwnd(_hwnd);
                    if (src != null)
                        src.AddHook(WndProcMoveSmoothHook);
                }
            }
            catch { }
        }

        private IntPtr WndProcMoveSmoothHook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == WM_ENTERSIZEMOVE)
                IsWindowMoving = true;
            else if (msg == WM_EXITSIZEMOVE)
                IsWindowMoving = false;
            return IntPtr.Zero;
        }

        private void BeginSmoothWindowDrag()
        {
            try
            {
                if (_hwnd == IntPtr.Zero)
                    _hwnd = new WindowInteropHelper(this).Handle;
                if (_hwnd != IntPtr.Zero)
                {
                    ReleaseCapture();
                    SendMessage(_hwnd, WM_NCLBUTTONDOWN, (IntPtr)HTCAPTION, IntPtr.Zero);
                    return;
                }
                DragMove();
            }
            catch { }
        }

        private static bool IsInteractiveElementHit(DependencyObject hit, DependencyObject stopAt)
        {
            DependencyObject cur = hit;
            int guard = 0;
            while (cur != null && cur != stopAt && guard++ < 48)
            {
                if (cur is TextBoxBase || cur is PasswordBox || cur is ButtonBase ||
                    cur is ScrollBar || cur is Thumb || cur is Slider || cur is ComboBox ||
                    cur is KineticScanOrbButton)
                {
                    return true;
                }

                FrameworkElement fe = cur as FrameworkElement;
                if (fe != null)
                {
                    if (fe.Cursor == Cursors.Hand || fe.Cursor == Cursors.SizeWE || fe.Cursor == Cursors.IBeam)
                        return true;
                }

                DependencyObject next = null;
                if (cur is Visual || cur is System.Windows.Media.Media3D.Visual3D)
                    next = VisualTreeHelper.GetParent(cur);
                if (next == null)
                    next = LogicalTreeHelper.GetParent(cur);
                cur = next;
            }
            return false;
        }

        private void OnWindowBlankMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton != MouseButton.Left || e.ButtonState != MouseButtonState.Pressed || e.ClickCount != 1)
                return;
            if (_isDraggingSheet)
                return;
            if (IsInteractiveElementHit(e.OriginalSource as DependencyObject, this))
                return;
            BeginSmoothWindowDrag();
        }

        private static Brush Freeze(Brush b)
        {
            if (b.CanFreeze) b.Freeze();
            return b;
        }

        private void InjectMinimalScrollbarStyle()
        {
            const string xaml = @"
<ResourceDictionary xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
                    xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>
  <Style x:Key='SlimThumb' TargetType='{x:Type Thumb}'>
    <Setter Property='Template'>
      <Setter.Value>
        <ControlTemplate TargetType='{x:Type Thumb}'>
          <Border Background='#CBD5E1' CornerRadius='3' Margin='1,0,1,0'/>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>
  <Style TargetType='{x:Type ScrollBar}'>
    <Setter Property='Width' Value='6'/>
    <Setter Property='Background' Value='Transparent'/>
    <Setter Property='Template'>
      <Setter.Value>
        <ControlTemplate TargetType='{x:Type ScrollBar}'>
          <Grid Background='Transparent' Width='6'>
            <Track x:Name='PART_Track' IsDirectionReversed='true'>
              <Track.Thumb>
                <Thumb Style='{StaticResource SlimThumb}'/>
              </Track.Thumb>
            </Track>
          </Grid>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>
</ResourceDictionary>";
            ResourceDictionary dict = (ResourceDictionary)XamlReader.Parse(xaml);
            Resources.MergedDictionaries.Add(dict);
        }

        private static BitmapSource LoadEmbeddedBrandLogo(bool whiteVariant)
        {
            return LoadEmbeddedPngResource(whiteVariant ? "SwiftClean.LogoWhite.png" : "SwiftClean.LogoColor.png");
        }

        private static BitmapSource LoadEmbeddedPngResource(string resName)
        {
            try
            {
                Stream st = Assembly.GetExecutingAssembly().GetManifestResourceStream(resName);
                if (st != null)
                {
                    using (st)
                    {
                        BitmapImage bmp = new BitmapImage();
                        bmp.BeginInit();
                        bmp.CacheOption = BitmapCacheOption.OnLoad;
                        bmp.StreamSource = st;
                        bmp.EndInit();
                        bmp.Freeze();
                        return bmp;
                    }
                }
            }
            catch
            {
            }
            return null;
        }

        /// <summary>
        /// 三层阶梯叠景架构：曜石黑窄导轨 -> 暖灰磨砂总览舱 -> 可向左如纸张覆盖推拉的纯白高定主画布 + 全屏彩色粒子烟花层
        /// </summary>
        private UIElement BuildTriSurfaceShell()
        {
            Grid outerWrap = new Grid { Margin = _useNativeDwmFrame ? new Thickness(0) : new Thickness(14) };

            Border windowCard = new Border
            {
                CornerRadius = _useNativeDwmFrame ? new CornerRadius(0) : new CornerRadius(24),
                Background = BrRailBlack
            };
            if (!_useNativeDwmFrame)
            {
                windowCard.Effect = new DropShadowEffect
                {
                    BlurRadius = 32,
                    ShadowDepth = 10,
                    Direction = 270,
                    Color = Colors.Black,
                    Opacity = 0.28
                };
            }

            _layeredStage = new Grid();

            // Layer 1: 左侧纯黑极简导航轨 (64px 可见区)
            Border blackRail = new Border
            {
                Width = 90,
                HorizontalAlignment = HorizontalAlignment.Left,
                CornerRadius = _useNativeDwmFrame ? new CornerRadius(0) : new CornerRadius(24, 0, 0, 24),
                Background = BrRailBlack,
                Child = BuildBlackNavRail()
            };
            Panel.SetZIndex(blackRail, 10);
            _layeredStage.Children.Add(blackRail);

            // Layer 2: 中间暖灰磨砂 Overview 舱 (叠压在黑轨右侧，自带 24px 左圆角 + 纸张覆盖渐暗遮罩)
            LinearGradientBrush warmStoneGrad = new LinearGradientBrush();
            warmStoneGrad.StartPoint = new Point(0, 0);
            warmStoneGrad.EndPoint = new Point(0.3, 1);
            warmStoneGrad.GradientStops.Add(new GradientStop(Color.FromRgb(0xD5, 0xCF, 0xCA), 0.0));
            warmStoneGrad.GradientStops.Add(new GradientStop(Color.FromRgb(0xE4, 0xE0, 0xDC), 0.48));
            warmStoneGrad.GradientStops.Add(new GradientStop(Color.FromRgb(0xCB, 0xC4, 0xBF), 1.0));
            warmStoneGrad.Freeze();

            Grid stoneLayerGrid = new Grid();
            stoneLayerGrid.Children.Add(BuildMiddleStoneOverview());
            _stoneCoverVeil = new Border
            {
                CornerRadius = new CornerRadius(24, 0, 0, 24),
                Background = new SolidColorBrush(Color.FromRgb(0x0E, 0x0E, 0x12)),
                Opacity = 0.0,
                IsHitTestVisible = false
            };
            stoneLayerGrid.Children.Add(_stoneCoverVeil);

            Border stoneOverview = new Border
            {
                Margin = new Thickness(64, 0, 0, 0),
                Width = 336,
                HorizontalAlignment = HorizontalAlignment.Left,
                CornerRadius = new CornerRadius(24, 0, 0, 24),
                Background = warmStoneGrad,
                Child = stoneLayerGrid
            };
            Panel.SetZIndex(stoneOverview, 20);
            _layeredStage.Children.Add(stoneOverview);

            // Layer 3: 右侧纯白清爽主画布 (可像高定白纸一样向左丝滑推拉覆盖中间栏：372px <-> 64px)
            Grid sheetContainer = new Grid();
            sheetContainer.Children.Add(BuildRightWhiteWorkspace());

            // 左侧纸边推拉触控条 (16px 隐形热区 + 纸脊指示胶囊)
            Border paperEdgeGrip = new Border
            {
                Width = 16,
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Stretch,
                Background = Brushes.Transparent,
                Cursor = Cursors.SizeWE
            };
            _paperGripPill = new Border
            {
                Width = 4.5,
                Height = 56,
                CornerRadius = new CornerRadius(2.5),
                Background = new SolidColorBrush(Color.FromRgb(0xD6, 0xD3, 0xCE)),
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(4, 0, 0, 0),
                IsHitTestVisible = false
            };
            paperEdgeGrip.Child = _paperGripPill;
            paperEdgeGrip.MouseEnter += delegate
            {
                _paperGripPill.Background = BrCrimson;
                _paperGripPill.Width = 5.5;
                _paperGripPill.Height = 68;
            };
            paperEdgeGrip.MouseLeave += delegate
            {
                if (!_isDraggingSheet)
                {
                    _paperGripPill.Background = new SolidColorBrush(Color.FromRgb(0xD6, 0xD3, 0xCE));
                    _paperGripPill.Width = 4.5;
                    _paperGripPill.Height = 56;
                }
            };
            paperEdgeGrip.MouseLeftButtonDown += OnPaperGripMouseDown;
            paperEdgeGrip.MouseMove += OnPaperGripMouseMove;
            paperEdgeGrip.MouseLeftButtonUp += OnPaperGripMouseUp;
            Panel.SetZIndex(paperEdgeGrip, 60);
            sheetContainer.Children.Add(paperEdgeGrip);

            // 零着色器开销的纸张左缘柔和渐隐阴影条（取代重度全屏 DropShadowEffect，彻底释放 ClearType 与 144Hz 拖拽帧率）
            LinearGradientBrush paperEdgeShadowBrush = new LinearGradientBrush();
            paperEdgeShadowBrush.StartPoint = new Point(0, 0.5);
            paperEdgeShadowBrush.EndPoint = new Point(1, 0.5);
            paperEdgeShadowBrush.GradientStops.Add(new GradientStop(Color.FromArgb(0, 0, 0, 0), 0.0));
            paperEdgeShadowBrush.GradientStops.Add(new GradientStop(Color.FromArgb(16, 0, 0, 0), 0.58));
            paperEdgeShadowBrush.GradientStops.Add(new GradientStop(Color.FromArgb(38, 0, 0, 0), 1.0));
            paperEdgeShadowBrush.Freeze();

            _whiteSheetEdgeShadow = new Border
            {
                Width = 22,
                HorizontalAlignment = HorizontalAlignment.Left,
                Margin = new Thickness(_sheetLeftOffset - 19, 10, 0, 10),
                Background = paperEdgeShadowBrush,
                Opacity = 0.72,
                IsHitTestVisible = false
            };
            Panel.SetZIndex(_whiteSheetEdgeShadow, 29);
            _layeredStage.Children.Add(_whiteSheetEdgeShadow);

            _whiteMainSheet = new Border
            {
                Margin = new Thickness(_sheetLeftOffset, 0, 0, 0),
                CornerRadius = _useNativeDwmFrame ? new CornerRadius(24, 0, 0, 24) : new CornerRadius(24),
                Background = BrWhiteCanvas,
                Child = sheetContainer
            };
            Panel.SetZIndex(_whiteMainSheet, 30);
            _layeredStage.Children.Add(_whiteMainSheet);

            // 左侧栏零延迟汉字功能悬浮提示胶囊 (高于三层画布，秒出简短功能提示)
            _railHoverBadge = BuildRailHoverBadgeControl();
            Panel.SetZIndex(_railHoverBadge, 940);
            _layeredStage.Children.Add(_railHoverBadge);

            // v7.8: 仅点击行前部文字描述时弹出的详情浮层（鼠标挪开即刻消失，彻底杜绝滑过按钮或行时乱弹黑框遮挡视线）
            _clickDetailCard = BuildClickDetailCardControl();
            Panel.SetZIndex(_clickDetailCard, 945);
            _layeredStage.Children.Add(_clickDetailCard);
            PreviewMouseWheel += delegate { HideClickDetailCard(); };
            Deactivated += delegate { HideClickDetailCard(); };

            // 软件说明弹窗遮罩层（版本更新简志 · 开发者信息 · 微信赞赏码）
            _aboutModalOverlay = BuildAboutModalOverlay();
            Panel.SetZIndex(_aboutModalOverlay, 960);
            _layeredStage.Children.Add(_aboutModalOverlay);

            // 使用手册弹窗遮罩层（全界面目录导览 · 按钮选项详解 · 一键拉起高清截图/GIF完整手册）
            _manualModalOverlay = BuildManualModalOverlay();
            Panel.SetZIndex(_manualModalOverlay, 965);
            _layeredStage.Children.Add(_manualModalOverlay);

            // 顶层全界面彩色圆形粒子爆炸画布 (跨越全部三层 1120×720)
            _fullBurstOverlay = new FullWindowParticleOverlay();
            Panel.SetZIndex(_fullBurstOverlay, 999);
            _layeredStage.Children.Add(_fullBurstOverlay);

            windowCard.Child = _layeredStage;
            outerWrap.Children.Add(windowCard);
            return outerWrap;
        }

        private static UIElement MakeBroomScanIcon(Color strokeMain, Color accentSparkle)
        {
            Canvas c = new Canvas { Width = 18, Height = 18, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            SolidColorBrush mainBr = new SolidColorBrush(strokeMain);
            SolidColorBrush accBr = new SolidColorBrush(accentSparkle);

            // 斜向扫把木柄 + 束环 + 扇形扫帚刷毛 + 清新闪烁星芒
            c.Children.Add(new Path
            {
                Data = Geometry.Parse("M 15.2,2.8 L 10.0,8.0 M 8.0,6.6 L 11.4,10.0"),
                Stroke = mainBr,
                StrokeThickness = 1.65,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round
            });
            c.Children.Add(new Path
            {
                Data = Geometry.Parse("M 7.8,7.2 L 3.0,11.6 L 6.4,15.0 L 10.8,10.2 Z M 4.8,12.8 L 6.9,10.7 M 6.0,14.0 L 8.1,11.9"),
                Stroke = mainBr,
                StrokeThickness = 1.45,
                StrokeLineJoin = PenLineJoin.Round,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round
            });
            c.Children.Add(new Path
            {
                Data = Geometry.Parse("M 14.6,10.2 V 13.4 M 13.0,11.8 H 16.2"),
                Stroke = accBr,
                StrokeThickness = 1.4,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round
            });
            return c;
        }

        private static void AttachDarkHoverTip(FrameworkElement target, string title, string detail)
        {
            // v7.8: 全面取消鼠标滑过自动弹出的悬浮黑框（防止遮挡右侧操作按钮与列表视线）。
            // 行详情统一收敛至 BindClickDetailOnDescription：仅点击前方描述时显示，鼠标移开即刻消失。
        }

        private Border BuildClickDetailCardControl()
        {
            Border card = new Border
            {
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Top,
                MaxWidth = 376,
                CornerRadius = new CornerRadius(8),
                Background = Freeze(new SolidColorBrush(Color.FromArgb(246, 0x18, 0x18, 0x1D))),
                BorderBrush = Freeze(new SolidColorBrush(Color.FromRgb(0x3F, 0x3F, 0x46))),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(11, 8, 11, 8),
                Visibility = Visibility.Collapsed,
                IsHitTestVisible = false
            };
            card.Effect = new DropShadowEffect
            {
                BlurRadius = 16,
                ShadowDepth = 4,
                Direction = 270,
                Color = Colors.Black,
                Opacity = 0.28
            };

            StackPanel sp = new StackPanel();
            _clickDetailTitle = new TextBlock
            {
                Text = "",
                FontSize = 11.8,
                FontWeight = FontWeights.SemiBold,
                Foreground = Brushes.White,
                TextWrapping = TextWrapping.Wrap
            };
            _clickDetailBody = new TextBlock
            {
                Text = "",
                FontSize = 11.0,
                Foreground = Freeze(new SolidColorBrush(Color.FromRgb(0xD4, 0xD4, 0xD8))),
                Margin = new Thickness(0, 4, 0, 0),
                TextWrapping = TextWrapping.Wrap
            };
            sp.Children.Add(_clickDetailTitle);
            sp.Children.Add(_clickDetailBody);
            card.Child = sp;
            return card;
        }

        public void ShowClickDetailCard(FrameworkElement descAnchor, string title, string detail)
        {
            if (_clickDetailCard == null || _layeredStage == null || descAnchor == null)
                return;

            _activeClickDetailTarget = descAnchor;
            _clickDetailTitle.Text = title ?? "";
            _clickDetailTitle.Visibility = string.IsNullOrEmpty(title) ? Visibility.Collapsed : Visibility.Visible;
            _clickDetailBody.Text = detail ?? "";
            _clickDetailBody.Margin = new Thickness(0, string.IsNullOrEmpty(title) ? 0 : 4, 0, 0);

            _clickDetailCard.Measure(new Size(376, 360));
            double cardW = Math.Max(220.0, _clickDetailCard.DesiredSize.Width);
            double cardH = Math.Max(54.0, _clickDetailCard.DesiredSize.Height);

            try
            {
                Point ptBottom = descAnchor.TranslatePoint(new Point(0, descAnchor.ActualHeight + 5), _layeredStage);
                Point ptTop = descAnchor.TranslatePoint(new Point(0, -cardH - 5), _layeredStage);
                double stageW = _layeredStage.ActualWidth > 200 ? _layeredStage.ActualWidth : 1120.0;
                double stageH = _layeredStage.ActualHeight > 200 ? _layeredStage.ActualHeight : 720.0;

                // 严格限制在左侧描述区正下方/正上方，绝不向右跨界遮挡右侧操作按钮列
                double maxLeft = Math.Max(80.0, stageW - cardW - 210.0);
                double leftX = Math.Max(70.0, Math.Min(maxLeft, ptBottom.X));
                double topY = (ptBottom.Y + cardH + 14.0 <= stageH)
                    ? ptBottom.Y
                    : Math.Max(16.0, ptTop.Y);

                _clickDetailCard.Margin = new Thickness(leftX, topY, 0, 0);
            }
            catch
            {
            }

            _clickDetailCard.Visibility = Visibility.Visible;
        }

        public void HideClickDetailCard()
        {
            _activeClickDetailTarget = null;
            if (_clickDetailCard != null)
                _clickDetailCard.Visibility = Visibility.Collapsed;
        }

        private void BindClickDetailOnDescription(FrameworkElement descTarget, string title, string detail, Action extraClickAction)
        {
            if (descTarget == null) return;
            Panel p = descTarget as Panel;
            if (p != null && p.Background == null)
                p.Background = Brushes.Transparent;

            descTarget.Cursor = Cursors.Hand;
            descTarget.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                if (extraClickAction != null)
                    extraClickAction();

                if (_activeClickDetailTarget == descTarget &&
                    _clickDetailCard != null &&
                    _clickDetailCard.Visibility == Visibility.Visible)
                {
                    HideClickDetailCard();
                }
                else
                {
                    ShowClickDetailCard(descTarget, title, detail);
                }
            };
            descTarget.MouseLeave += delegate
            {
                if (_activeClickDetailTarget == descTarget)
                {
                    HideClickDetailCard();
                }
            };
        }

        private Border BuildRailHoverBadgeControl()
        {
            Border pill = new Border
            {
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(62, 100, 0, 0),
                CornerRadius = new CornerRadius(9),
                Background = new SolidColorBrush(Color.FromRgb(0x16, 0x16, 0x1C)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(180, 0xEF, 0x3B, 0x39)),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(11, 6, 12, 6),
                Visibility = Visibility.Collapsed,
                IsHitTestVisible = false
            };
            pill.Effect = new DropShadowEffect
            {
                BlurRadius = 16,
                ShadowDepth = 3,
                Direction = 270,
                Color = Colors.Black,
                Opacity = 0.34
            };

            StackPanel row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            row.Children.Add(new Border
            {
                Width = 6,
                Height = 6,
                CornerRadius = new CornerRadius(3),
                Background = BrCrimson,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 7, 0)
            });
            _railHoverTitle = new TextBlock
            {
                Text = "共识清理",
                FontSize = 12.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = Brushes.White,
                VerticalAlignment = VerticalAlignment.Center
            };
            row.Children.Add(_railHoverTitle);
            _railHoverDesc = new TextBlock
            {
                Text = " · 开源白名单秒清",
                FontSize = 11.2,
                Foreground = new SolidColorBrush(Color.FromRgb(0xB4, 0xB4, 0xBE)),
                VerticalAlignment = VerticalAlignment.Center
            };
            row.Children.Add(_railHoverDesc);
            pill.Child = row;
            return pill;
        }

        public void ShowRailHoverBadge(FrameworkElement anchor, string shortTitle, string briefDesc)
        {
            if (_railHoverBadge == null || _layeredStage == null || anchor == null)
                return;
            _railHoverTitle.Text = shortTitle;
            _railHoverDesc.Text = string.IsNullOrEmpty(briefDesc) ? "" : (" · " + briefDesc);
            try
            {
                Point pt = anchor.TranslatePoint(new Point(anchor.ActualWidth, anchor.ActualHeight * 0.5), _layeredStage);
                double topY = Math.Max(14.0, Math.Min(_layeredStage.ActualHeight > 100 ? _layeredStage.ActualHeight - 44.0 : 650.0, pt.Y - 15.0));
                _railHoverBadge.Margin = new Thickness(60, topY, 0, 0);
            }
            catch
            {
            }
            _railHoverBadge.Visibility = Visibility.Visible;
        }

        private void HideRailHoverBadge()
        {
            if (_railHoverBadge != null)
                _railHoverBadge.Visibility = Visibility.Collapsed;
        }

        // ====== Paper-Sheet Layer 3 丝滑推拉覆盖控制器 ======
        public void ApplySheetLeftOffset(double leftPx)
        {
            double clamped = Math.Max(SheetMinLeft, Math.Min(SheetMaxLeft, leftPx));
            _sheetLeftOffset = clamped;
            if (_whiteMainSheet != null)
                _whiteMainSheet.Margin = new Thickness(clamped, 0, 0, 0);

            double coverRatio = (SheetMaxLeft - clamped) / (SheetMaxLeft - SheetMinLeft);
            if (_stoneCoverVeil != null)
                _stoneCoverVeil.Opacity = coverRatio * 0.28;

            if (_whiteSheetEdgeShadow != null)
            {
                _whiteSheetEdgeShadow.Margin = new Thickness(clamped - 19, 10, 0, 10);
                _whiteSheetEdgeShadow.Opacity = 0.65 + coverRatio * 0.35;
            }

            if (_txtSheetTogglePill != null)
            {
                _txtSheetTogglePill.Text = (clamped <= 218.0) ? "▶ 展开总览" : "◀ 铺开纸面";
            }
        }

        private void OnPaperGripMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (_layeredStage == null) return;
            e.Handled = true;
            StopSheetSpringAnim();
            _isDraggingSheet = true;
            _sheetDragMoved = false;
            _sheetDragStartMouse = e.GetPosition(_layeredStage);
            _sheetDragStartOffset = _sheetLeftOffset;
            UIElement grip = sender as UIElement;
            if (grip != null) grip.CaptureMouse();
        }

        private void OnPaperGripMouseMove(object sender, MouseEventArgs e)
        {
            if (!_isDraggingSheet || _layeredStage == null) return;
            Point cur = e.GetPosition(_layeredStage);
            double dx = cur.X - _sheetDragStartMouse.X;
            if (Math.Abs(dx) > 3.5)
                _sheetDragMoved = true;
            if (_sheetDragMoved)
                ApplySheetLeftOffset(_sheetDragStartOffset + dx);
        }

        private void OnPaperGripMouseUp(object sender, MouseButtonEventArgs e)
        {
            if (!_isDraggingSheet) return;
            e.Handled = true;
            _isDraggingSheet = false;
            UIElement grip = sender as UIElement;
            if (grip != null) grip.ReleaseMouseCapture();

            if (_paperGripPill != null)
            {
                _paperGripPill.Background = new SolidColorBrush(Color.FromRgb(0xD6, 0xD3, 0xCE));
                _paperGripPill.Width = 4.5;
                _paperGripPill.Height = 56;
            }

            if (!_sheetDragMoved)
            {
                TogglePaperSheetSpread();
                return;
            }

            // 近边缘轻盈磁吸，中段支持任意比例纸张层叠悬停
            if (_sheetLeftOffset < 108.0)
                AnimateSheetTo(SheetMinLeft);
            else if (_sheetLeftOffset > 332.0)
                AnimateSheetTo(SheetMaxLeft);
        }

        private void TogglePaperSheetSpread()
        {
            double target = (_sheetLeftOffset > (SheetMinLeft + SheetMaxLeft) * 0.5) ? SheetMinLeft : SheetMaxLeft;
            AnimateSheetTo(target);
        }

        private void AnimateSheetTo(double targetLeft)
        {
            _sheetAnimFrom = _sheetLeftOffset;
            _sheetAnimTo = Math.Max(SheetMinLeft, Math.Min(SheetMaxLeft, targetLeft));
            _sheetAnimStartUtc = DateTime.UtcNow;
            if (!_sheetAnimHooked)
            {
                CompositionTarget.Rendering += OnSheetAnimTick;
                _sheetAnimHooked = true;
            }
        }

        private void StopSheetSpringAnim()
        {
            if (_sheetAnimHooked)
            {
                CompositionTarget.Rendering -= OnSheetAnimTick;
                _sheetAnimHooked = false;
            }
        }

        private void OnSheetAnimTick(object sender, EventArgs e)
        {
            double t = (DateTime.UtcNow - _sheetAnimStartUtc).TotalMilliseconds / 240.0;
            if (t >= 1.0)
            {
                ApplySheetLeftOffset(_sheetAnimTo);
                StopSheetSpringAnim();
                return;
            }
            double ease = 1.0 - Math.Pow(1.0 - t, 3.0);
            ApplySheetLeftOffset(_sheetAnimFrom + (_sheetAnimTo - _sheetAnimFrom) * ease);
        }

        private void TriggerFullScreenBurstFromChamber()
        {
            if (_fullBurstOverlay == null || _layeredStage == null)
                return;
            Point center = new Point(880, 140);
            try
            {
                if (_kineticChamber != null && _kineticChamber.ActualWidth > 10)
                {
                    center = _kineticChamber.TranslatePoint(
                        new Point(_kineticChamber.ActualWidth * 0.5, _kineticChamber.ActualHeight * 0.5),
                        _layeredStage);
                }
            }
            catch
            {
            }
            _fullBurstOverlay.TriggerFullScreenBurst(center);
        }

        private UIElement BuildBlackNavRail()
        {
            Grid rail = new Grid { Width = 64, HorizontalAlignment = HorizontalAlignment.Left };
            rail.RowDefinitions.Add(new RowDefinition { Height = new GridLength(78) });
            rail.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            rail.RowDefinitions.Add(new RowDefinition { Height = new GridLength(116) });

            // 顶部区域：可拖拽 + 官方三维折叠 S 丝带品牌 Logo (图2提取内嵌资源，支持单击切换彩标/白标)
            Border dragTop = new Border { Background = Brushes.Transparent };
            dragTop.MouseLeftButtonDown += OnSafeDragAreaDown;

            Border logoWrap = new Border
            {
                Width = 44,
                Height = 44,
                CornerRadius = new CornerRadius(12),
                Background = Brushes.Transparent,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Cursor = Cursors.Hand
            };

            _brandLogoImg = new Image
            {
                Width = 34,
                Height = 34,
                Stretch = Stretch.Uniform,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Source = LoadEmbeddedBrandLogo(false)
            };
            RenderOptions.SetBitmapScalingMode(_brandLogoImg, BitmapScalingMode.HighQuality);
            logoWrap.Child = _brandLogoImg;

            logoWrap.MouseEnter += delegate
            {
                logoWrap.Background = new SolidColorBrush(Color.FromRgb(0x1E, 0x20, 0x2A));
                ShowRailHoverBadge(logoWrap, "敏清 SwiftClean", "点击切换彩/纯白徽标");
            };
            logoWrap.MouseLeave += delegate
            {
                logoWrap.Background = Brushes.Transparent;
                HideRailHoverBadge();
            };
            logoWrap.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                _useWhiteBrandLogo = !_useWhiteBrandLogo;
                BitmapSource nextLogo = LoadEmbeddedBrandLogo(_useWhiteBrandLogo);
                if (nextLogo != null)
                    _brandLogoImg.Source = nextLogo;
            };

            dragTop.Child = logoWrap;
            Grid.SetRow(dragTop, 0);
            rail.Children.Add(dragTop);

            // 中部导航图标组 (鼠标悬停零延迟弹出简短中文功能提示)
            StackPanel navStack = new StackPanel
            {
                VerticalAlignment = VerticalAlignment.Top,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 10, 0, 0)
            };

            navStack.Children.Add(CreateNavIcon("CLEAN", "共识清理", "开源白名单秒清", "M 4,5 H 16 V 9 H 4 Z M 4,12 H 11 V 16 H 4 Z M 13,12 H 16 V 16 H 13 Z", true));
            navStack.Children.Add(CreateNavIcon("RADAR", "全盘透视", "大目录排行·巨型查重·7日追踪", "M 10,3 A 7,7 0 1 0 10,17 A 7,7 0 1 0 10,3 Z M 10,6.5 A 3.5,3.5 0 1 0 10,13.5 M 10,10 L 15,5", false));
            navStack.Children.Add(CreateNavIcon("LAB", "存储扩展", "三大系统巨兽调优·跨卷搬家", "M 10,2.5 L 17,6.5 V 13.5 L 10,17.5 L 3,13.5 V 6.5 Z M 10,7 V 13 M 7,10 H 13", false));
            navStack.Children.Add(CreateNavIcon("VAULT", "后悔归位", "批次还原与安全铁锁", "M 5,9 H 15 V 16.5 H 5 Z M 7,9 V 6.5 A 3,3 0 0 1 13,6.5 V 9", false));

            Grid.SetRow(navStack, 1);
            rail.Children.Add(navStack);

            // 底部工具组：重新体检 + 软件说明（版本更新 / 开发者信息 / 赞赏码）
            StackPanel bottomStack = new StackPanel
            {
                VerticalAlignment = VerticalAlignment.Bottom,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 0, 0, 14)
            };

            Border btnRescan = new Border
            {
                Width = 38,
                Height = 38,
                CornerRadius = new CornerRadius(11),
                Margin = new Thickness(0, 0, 0, 8),
                Background = Brushes.Transparent,
                Cursor = Cursors.Hand,
                HorizontalAlignment = HorizontalAlignment.Center,
                Child = MakeStrokeIcon("M 15.5,6.5 A 5.5,5.5 0 1 0 16.5,10.5 M 15.5,3.2 V 6.8 H 11.9", Color.FromRgb(0xA1, 0xA1, 0xAA))
            };
            btnRescan.MouseEnter += delegate
            {
                btnRescan.Background = new SolidColorBrush(Color.FromRgb(0x22, 0x22, 0x28));
                ShowRailHoverBadge(btnRescan, "重新体检", "重扫当前磁盘");
            };
            btnRescan.MouseLeave += delegate
            {
                btnRescan.Background = Brushes.Transparent;
                HideRailHoverBadge();
            };
            btnRescan.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                TriggerScanAsync(_currentScope, _currentScope == ExecutionScope.SandboxTargetRange);
            };
            bottomStack.Children.Add(btnRescan);

            _btnAboutRail = new Border
            {
                Width = 38,
                Height = 38,
                CornerRadius = new CornerRadius(11),
                Margin = new Thickness(0, 0, 0, 8),
                Background = Brushes.Transparent,
                Cursor = Cursors.Hand,
                HorizontalAlignment = HorizontalAlignment.Center,
                Child = MakeAboutInfoIcon(Color.FromRgb(0xB4, 0xB4, 0xBE))
            };
            _btnAboutRail.MouseEnter += delegate
            {
                if (_aboutModalOverlay == null || _aboutModalOverlay.Visibility != Visibility.Visible)
                    _btnAboutRail.Background = new SolidColorBrush(Color.FromRgb(0x22, 0x22, 0x28));
                ShowRailHoverBadge(_btnAboutRail, "软件说明", "版本日志 · 开发者与赞赏");
            };
            _btnAboutRail.MouseLeave += delegate
            {
                if (_aboutModalOverlay == null || _aboutModalOverlay.Visibility != Visibility.Visible)
                    _btnAboutRail.Background = Brushes.Transparent;
                HideRailHoverBadge();
            };
            _btnAboutRail.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                HideRailHoverBadge();
                ShowManualModal(false);
                bool nextOpen = (_aboutModalOverlay == null || _aboutModalOverlay.Visibility != Visibility.Visible);
                ShowAboutModal(nextOpen);
            };
            bottomStack.Children.Add(_btnAboutRail);

            // 左侧最下方专属按钮：使用手册（有目录的全界面按钮速查 + 一键打开高清截图/GIF图文手册）
            _btnManualRail = new Border
            {
                Width = 38,
                Height = 38,
                CornerRadius = new CornerRadius(11),
                Background = Brushes.Transparent,
                Cursor = Cursors.Hand,
                HorizontalAlignment = HorizontalAlignment.Center,
                Child = MakeManualBookIcon(Color.FromRgb(0xB4, 0xB4, 0xBE))
            };
            _btnManualRail.MouseEnter += delegate
            {
                if (_manualModalOverlay == null || _manualModalOverlay.Visibility != Visibility.Visible)
                    _btnManualRail.Background = new SolidColorBrush(Color.FromRgb(0x22, 0x22, 0x28));
                ShowRailHoverBadge(_btnManualRail, "使用手册", "全界面目录 · 截图与动图指南");
            };
            _btnManualRail.MouseLeave += delegate
            {
                if (_manualModalOverlay == null || _manualModalOverlay.Visibility != Visibility.Visible)
                    _btnManualRail.Background = Brushes.Transparent;
                HideRailHoverBadge();
            };
            _btnManualRail.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                HideRailHoverBadge();
                ShowAboutModal(false);
                bool nextOpen = (_manualModalOverlay == null || _manualModalOverlay.Visibility != Visibility.Visible);
                ShowManualModal(nextOpen);
            };
            bottomStack.Children.Add(_btnManualRail);

            Grid.SetRow(bottomStack, 2);
            rail.Children.Add(bottomStack);

            return rail;
        }

        private Border CreateNavIcon(string pageKey, string shortTitle, string briefDesc, string pathGeom, bool isDefault)
        {
            Border b = new Border
            {
                Tag = pageKey,
                Width = 40,
                Height = 40,
                CornerRadius = new CornerRadius(12),
                Margin = new Thickness(0, 0, 0, 12),
                Background = isDefault ? new SolidColorBrush(Color.FromRgb(0x26, 0x26, 0x2E)) : Brushes.Transparent,
                Cursor = Cursors.Hand
            };

            Grid inner = new Grid();
            Border redDot = new Border
            {
                Width = 3,
                Height = 14,
                CornerRadius = new CornerRadius(1.5),
                Background = BrCrimson,
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Center,
                Visibility = isDefault ? Visibility.Visible : Visibility.Collapsed
            };
            inner.Children.Add(redDot);
            inner.Children.Add(MakeStrokeIcon(pathGeom, isDefault ? Colors.White : Color.FromRgb(0x8E, 0x8E, 0x98)));
            b.Child = inner;

            b.MouseEnter += delegate
            {
                if (!string.Equals(_activeNavPage, pageKey, StringComparison.Ordinal))
                    b.Background = new SolidColorBrush(Color.FromRgb(0x1D, 0x1D, 0x24));
                ShowRailHoverBadge(b, shortTitle, briefDesc);
            };
            b.MouseLeave += delegate
            {
                bool active = string.Equals(_activeNavPage, pageKey, StringComparison.Ordinal);
                b.Background = active ? new SolidColorBrush(Color.FromRgb(0x26, 0x26, 0x2E)) : Brushes.Transparent;
                HideRailHoverBadge();
            };

            b.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                SwitchNavPage(pageKey);
            };

            _navButtons.Add(b);
            return b;
        }

        private void UpdateCleanDashboardCollapseState()
        {
            bool isClean = string.Equals(_activeNavPage, "CLEAN", StringComparison.Ordinal);
            if (_upperCleanHeroWrap != null)
                _upperCleanHeroWrap.Visibility = isClean ? Visibility.Visible : Visibility.Collapsed;
            if (_upperCleanTrioWrap != null)
                _upperCleanTrioWrap.Visibility = isClean ? Visibility.Visible : Visibility.Collapsed;
            if (_subPageCompactBar != null)
                _subPageCompactBar.Visibility = isClean ? Visibility.Collapsed : Visibility.Visible;
        }

        private void SwitchNavPage(string pageKey)
        {
            HideClickDetailCard();
            _activeNavPage = pageKey;
            for (int i = 0; i < _navButtons.Count; i++)
            {
                Border nb = _navButtons[i];
                bool active = string.Equals(nb.Tag as string, pageKey, StringComparison.Ordinal);
                nb.Background = active ? new SolidColorBrush(Color.FromRgb(0x26, 0x26, 0x2E)) : Brushes.Transparent;
                Grid g = nb.Child as Grid;
                if (g != null && g.Children.Count >= 2)
                {
                    g.Children[0].Visibility = active ? Visibility.Visible : Visibility.Collapsed;
                    Path p = g.Children[1] as Path;
                    if (p != null)
                        p.Stroke = new SolidColorBrush(active ? Colors.White : Color.FromRgb(0x8E, 0x8E, 0x98));
                }
            }
            UpdateCleanDashboardCollapseState();
            RebuildWorkbenchList();
        }

        /// <summary>
        /// 中间暖灰磨砂 Overview 栏：复刻参考图黑色质感磁盘主卡 + 白胶囊筛选 + 2×2 黑曜四象限卡
        /// </summary>
        private UIElement BuildMiddleStoneOverview()
        {
            // 可见宽度为 372 - 64 = 308px，内容宽度取 268px + 左右各 20px 对称呼吸留白，绝不被右侧白卡片遮挡
            Grid col = new Grid { Width = 268, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(20, 18, 0, 14) };
            col.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            col.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            col.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            col.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            col.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            col.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            // 1. SwiftClean 标题行 + 右侧雅致克制的产品理念微签（点击亦可打开软件说明）
            Grid head = new Grid { Background = Brushes.Transparent, Margin = new Thickness(0, 2, 0, 12) };
            head.MouseLeftButtonDown += OnSafeDragAreaDown;

            TextBlock ovTitle = new TextBlock
            {
                Text = "SwiftClean",
                FontSize = 22,
                FontWeight = FontWeights.SemiBold,
                Foreground = BrInkPrimary,
                VerticalAlignment = VerticalAlignment.Center
            };
            head.Children.Add(ovTitle);

            TextBlock ovMotto = new TextBlock
            {
                Text = "零驻留 · 永久免费",
                FontSize = 10.5,
                FontWeight = FontWeights.Medium,
                Foreground = Freeze(new SolidColorBrush(Color.FromRgb(0x6D, 0x67, 0x61))),
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(0, 0, 1, 3),
                Cursor = Cursors.Hand
            };
            ovMotto.MouseEnter += delegate
            {
                ovMotto.Foreground = BrInkPrimary;
            };
            ovMotto.MouseLeave += delegate
            {
                ovMotto.Foreground = Freeze(new SolidColorBrush(Color.FromRgb(0x6D, 0x67, 0x61)));
            };
            ovMotto.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                ShowAboutModal(true);
            };
            head.Children.Add(ovMotto);

            Grid.SetRow(head, 0);
            col.Children.Add(head);

            // 2. 哑光黑曜系统盘主卡 (复刻参考图 Payoneer 35,900.50 黑卡质感 + 暖红柔光角)
            LinearGradientBrush cardGrad = new LinearGradientBrush();
            cardGrad.StartPoint = new Point(0, 0);
            cardGrad.EndPoint = new Point(1, 1);
            cardGrad.GradientStops.Add(new GradientStop(Color.FromRgb(0x23, 0x22, 0x27), 0.0));
            cardGrad.GradientStops.Add(new GradientStop(Color.FromRgb(0x15, 0x15, 0x18), 0.68));
            cardGrad.GradientStops.Add(new GradientStop(Color.FromRgb(0x33, 0x1B, 0x1D), 1.0));
            cardGrad.Freeze();

            Border heroDriveCard = new Border
            {
                Height = 138,
                CornerRadius = new CornerRadius(16),
                Background = cardGrad,
                BorderBrush = Freeze(new SolidColorBrush(Color.FromArgb(40, 255, 255, 255))),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(16, 13, 16, 13)
            };

            Grid dcGrid = new Grid();
            dcGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            dcGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            dcGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            dcGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            Grid dcTop = new Grid();
            StackPanel dcBrand = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            dcBrand.Children.Add(new Border
            {
                Width = 9,
                Height = 9,
                CornerRadius = new CornerRadius(4.5),
                BorderBrush = BrCrimson,
                BorderThickness = new Thickness(2),
                Margin = new Thickness(0, 0, 7, 0)
            });
            dcBrand.Children.Add(new TextBlock
            {
                Text = "Windows 系统盘 (C:)",
                FontSize = 11.8,
                FontWeight = FontWeights.Medium,
                Foreground = new SolidColorBrush(Color.FromRgb(0xD4, 0xD4, 0xD8))
            });
            dcTop.Children.Add(dcBrand);

            _txtDriveUsedPct = new TextBlock
            {
                Text = "读取中...",
                FontSize = 11,
                Foreground = new SolidColorBrush(Color.FromRgb(0xFC, 0xA5, 0xA5)),
                HorizontalAlignment = HorizontalAlignment.Right
            };
            dcTop.Children.Add(_txtDriveUsedPct);
            Grid.SetRow(dcTop, 0);
            dcGrid.Children.Add(dcTop);

            StackPanel dcMid = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 6, 0, 2) };
            _txtDriveFreeBig = new TextBlock
            {
                Text = "--.-- GB",
                FontSize = 26,
                FontWeight = FontWeights.SemiBold,
                Foreground = Brushes.White
            };
            dcMid.Children.Add(_txtDriveFreeBig);
            Grid.SetRow(dcMid, 1);
            dcGrid.Children.Add(dcMid);

            Border barTrack = new Border
            {
                Height = 5,
                CornerRadius = new CornerRadius(2.5),
                Background = new SolidColorBrush(Color.FromRgb(0x32, 0x32, 0x3A)),
                Margin = new Thickness(0, 4, 0, 8)
            };
            StackPanel dualBar = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Left };
            _barDriveFill = new Border
            {
                Height = 5,
                Width = 140,
                CornerRadius = new CornerRadius(2.5, 0, 0, 2.5),
                Background = BrCrimson
            };
            _barDriveForecast = new Border
            {
                Height = 5,
                Width = 0,
                CornerRadius = new CornerRadius(0, 2.5, 2.5, 0),
                Background = new SolidColorBrush(Color.FromRgb(0xFB, 0xBF, 0x24))
            };
            dualBar.Children.Add(_barDriveFill);
            dualBar.Children.Add(_barDriveForecast);
            barTrack.Child = dualBar;
            Grid.SetRow(barTrack, 2);
            dcGrid.Children.Add(barTrack);

            _txtDriveMeta = new TextBlock
            {
                Text = "正在探测本机磁盘与跨盘后悔舱...",
                FontSize = 10.8,
                Foreground = new SolidColorBrush(Color.FromRgb(0xA1, 0xA1, 0xAA)),
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            Grid.SetRow(_txtDriveMeta, 3);
            dcGrid.Children.Add(_txtDriveMeta);

            heroDriveCard.Child = dcGrid;
            Grid.SetRow(heroDriveCard, 1);
            col.Children.Add(heroDriveCard);

            // 3. 白灰胶囊等级快筛 (复刻参考图 EUR | USD | UAH 胶囊)
            StackPanel pillRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Margin = new Thickness(0, 12, 0, 14)
            };
            pillRow.Children.Add(CreateStoneGradePill("ALL", "全部", true));
            pillRow.Children.Add(CreateStoneGradePill("S", "S 必清", false));
            pillRow.Children.Add(CreateStoneGradePill("A", "A 秒清", false));
            pillRow.Children.Add(CreateStoneGradePill("B", "B 审慎", false));
            pillRow.Children.Add(CreateStoneGradePill("L", "L 铁锁", false));
            Grid.SetRow(pillRow, 2);
            col.Children.Add(pillRow);

            // 4. 分区小标题
            TextBlock quadHead = new TextBlock
            {
                Text = "四象限来源分布 (点击单筛)",
                FontSize = 11.6,
                FontWeight = FontWeights.Medium,
                Foreground = new SolidColorBrush(Color.FromRgb(0x44, 0x40, 0x3C)),
                Margin = new Thickness(2, 0, 0, 8)
            };
            Grid.SetRow(quadHead, 3);
            col.Children.Add(quadHead);

            // 5. 2×2 黑曜微光四宫格 (复刻参考图左下 Last transactions 2×2 深色卡片)
            UniformGrid quadGrid = new UniformGrid { Rows = 2, Columns = 2, VerticalAlignment = VerticalAlignment.Top };
            quadGrid.Children.Add(CreateQuadrantDarkTile(0, "SYS_BRW", "系统与浏览器", "Temp / 更新 / 缓存", Color.FromRgb(0x3B, 0x1D, 0x20)));
            quadGrid.Children.Add(CreateQuadrantDarkTile(1, "PKG_WOF", "研发与压缩库", "npm / 构建 / WOF", Color.FromRgb(0x1E, 0x29, 0x28)));
            quadGrid.Children.Add(CreateQuadrantDarkTile(2, "IM_INST", "办公与安装包", "飞书升级包 / 旧安装包", Color.FromRgb(0x2B, 0x23, 0x1B)));
            quadGrid.Children.Add(CreateQuadrantDarkTile(3, "IDE", "IDE 与冷会话", "VS Code / 历史快照", Color.FromRgb(0x22, 0x20, 0x2E)));
            Grid.SetRow(quadGrid, 4);
            col.Children.Add(quadGrid);

            // 6. 底部居中「圆形彩色粒子涡流扫描球按钮」：平时彩粒轻盈游动，点击后高速顺时针旋转至扫描结束
            Grid orbHost = new Grid
            {
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Stretch,
                Margin = new Thickness(0, 8, 0, 0)
            };
            _scanOrbBtn = new KineticScanOrbButton
            {
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            AttachDarkHoverTip(
                _scanOrbBtn,
                "全盘多线程体检扫描",
                "点击启动 C: 盘开源白名单、重复大文件雷达与跨卷存储迁移全链路扫描（粒子高速顺时针涡流旋转）");
            _scanOrbBtn.ScanRequested += delegate
            {
                TriggerScanAsync(_currentScope, _currentScope == ExecutionScope.SandboxTargetRange);
            };
            orbHost.Children.Add(_scanOrbBtn);
            Grid.SetRow(orbHost, 5);
            col.Children.Add(orbHost);

            return col;
        }

        private Border CreateStoneGradePill(string gradeKey, string label, bool isDefault)
        {
            Border pill = new Border
            {
                Tag = gradeKey,
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(9, 5, 9, 5),
                Margin = new Thickness(0, 0, 5, 0),
                Background = isDefault ? Brushes.White : new SolidColorBrush(Color.FromArgb(120, 0xFF, 0xFF, 0xFF)),
                Cursor = Cursors.Hand
            };
            TextBlock tb = new TextBlock
            {
                Text = label,
                FontSize = 11,
                FontWeight = isDefault ? FontWeights.SemiBold : FontWeights.Normal,
                Foreground = isDefault ? BrInkPrimary : new SolidColorBrush(Color.FromRgb(0x57, 0x53, 0x4E))
            };
            pill.Child = tb;
            pill.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                _activeNavPage = "CLEAN";
                _activeGradeFilter = gradeKey;
                RefreshGradePillVisuals();
                RebuildWorkbenchList();
            };
            _gradePills.Add(pill);
            return pill;
        }

        private void RefreshGradePillVisuals()
        {
            for (int i = 0; i < _gradePills.Count; i++)
            {
                Border p = _gradePills[i];
                bool on = string.Equals(p.Tag as string, _activeGradeFilter, StringComparison.Ordinal);
                p.Background = on ? Brushes.White : new SolidColorBrush(Color.FromArgb(120, 0xFF, 0xFF, 0xFF));
                TextBlock tb = p.Child as TextBlock;
                if (tb != null)
                {
                    tb.FontWeight = on ? FontWeights.SemiBold : FontWeights.Normal;
                    tb.Foreground = on ? BrInkPrimary : new SolidColorBrush(Color.FromRgb(0x57, 0x53, 0x4E));
                }
            }
        }

        private Border CreateQuadrantDarkTile(int index, string quadKey, string title, string sub, Color glowTint)
        {
            LinearGradientBrush grad = new LinearGradientBrush();
            grad.StartPoint = new Point(0, 0);
            grad.EndPoint = new Point(1, 1);
            grad.GradientStops.Add(new GradientStop(Color.FromRgb(0x1B, 0x1B, 0x1F), 0.0));
            grad.GradientStops.Add(new GradientStop(glowTint, 1.0));
            grad.Freeze();

            Border tile = new Border
            {
                Tag = quadKey,
                Height = 96,
                CornerRadius = new CornerRadius(14),
                Background = grad,
                BorderBrush = Brushes.Transparent,
                BorderThickness = new Thickness(1.5),
                Margin = new Thickness(index % 2 == 0 ? 0 : 5, index < 2 ? 0 : 8, index % 2 == 0 ? 5 : 0, 0),
                Padding = new Thickness(12, 10, 12, 10),
                Cursor = Cursors.Hand
            };

            Grid g = new Grid();
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            TextBlock tbTitle = new TextBlock
            {
                Text = title,
                FontSize = 11.5,
                FontWeight = FontWeights.Medium,
                Foreground = new SolidColorBrush(Color.FromRgb(0xE4, 0xE4, 0xE7))
            };
            Grid.SetRow(tbTitle, 0);
            g.Children.Add(tbTitle);

            TextBlock tbVal = new TextBlock
            {
                Text = "0 B",
                FontSize = 16.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = Brushes.White,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(0, 0, 0, 2)
            };
            _quadValues[index] = tbVal;
            Grid.SetRow(tbVal, 1);
            g.Children.Add(tbVal);

            TextBlock tbSub = new TextBlock
            {
                Text = sub,
                FontSize = 10.2,
                Foreground = new SolidColorBrush(Color.FromRgb(0xA1, 0xA1, 0xAA)),
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            _quadCounts[index] = tbSub;
            Grid.SetRow(tbSub, 2);
            g.Children.Add(tbSub);

            tile.Child = g;
            tile.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                _activeQuadrantFilter = (_activeQuadrantFilter == quadKey) ? "" : quadKey;
                for (int k = 0; k < _quadTiles.Length; k++)
                {
                    if (_quadTiles[k] != null)
                        _quadTiles[k].BorderBrush = (string.Equals(_quadTiles[k].Tag as string, _activeQuadrantFilter, StringComparison.Ordinal))
                            ? BrCrimson
                            : Brushes.Transparent;
                }
                SwitchNavPage("CLEAN");
            };

            _quadTiles[index] = tile;
            return tile;
        }

        /// <summary>
        /// 右侧纯白清爽主画布：v7.9 支持子工作台自动折叠上半区（释放 +218px 列表纵向视野，防止在雷达/腾挪/后悔仓误点一键清理）
        /// </summary>
        private UIElement BuildRightWhiteWorkspace()
        {
            Grid ws = new Grid { Margin = new Thickness(26, 18, 24, 18) };
            ws.RowDefinitions.Add(new RowDefinition { Height = new GridLength(44) });
            ws.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            ws.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            ws.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            ws.RowDefinitions.Add(new RowDefinition { Height = new GridLength(32) });
            ws.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            UIElement topBar = BuildWhiteTopBar();
            Grid.SetRow(topBar, 0);
            ws.Children.Add(topBar);

            _upperCleanHeroWrap = new Border { Height = 178, Child = BuildUpperHeroSplit() };
            Grid.SetRow(_upperCleanHeroWrap, 1);
            ws.Children.Add(_upperCleanHeroWrap);

            _upperCleanTrioWrap = new Border { Height = 78, Child = BuildThreeBlackCards() };
            Grid.SetRow(_upperCleanTrioWrap, 2);
            ws.Children.Add(_upperCleanTrioWrap);

            _subPageCompactBar = BuildSubPageCompactContextBar();
            Grid.SetRow(_subPageCompactBar, 3);
            ws.Children.Add(_subPageCompactBar);

            UIElement listHeader = BuildListSectionHeader();
            Grid.SetRow(listHeader, 4);
            ws.Children.Add(listHeader);

            ScrollViewer sv = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Focusable = false,
                Background = Brushes.Transparent,
                Margin = new Thickness(0, 4, 0, 0)
            };
            _listHost = new StackPanel();
            sv.Content = _listHost;
            Grid.SetRow(sv, 5);
            ws.Children.Add(sv);

            return ws;
        }

        private Border BuildSubPageCompactContextBar()
        {
            Border bar = new Border
            {
                CornerRadius = new CornerRadius(12),
                Background = new SolidColorBrush(Color.FromRgb(0xF6, 0xF5, 0xF3)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(0xE6, 0xE4, 0xDF)),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(14, 7, 12, 7),
                Margin = new Thickness(0, 6, 0, 8),
                Visibility = Visibility.Collapsed
            };

            Grid row = new Grid();
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            StackPanel leftInfo = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            Border dot = new Border
            {
                Width = 7,
                Height = 7,
                CornerRadius = new CornerRadius(3.5),
                Background = new SolidColorBrush(Color.FromRgb(0x16, 0xA3, 0x4A)),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 8, 0)
            };
            leftInfo.Children.Add(dot);

            _txtSubPageSummary = new TextBlock
            {
                Text = "沉浸工作台视图 · 已自动收起清理仪表盘，双击列表项可直开目录核验",
                FontSize = 11.8,
                Foreground = BrInkSecondary,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            leftInfo.Children.Add(_txtSubPageSummary);
            Grid.SetColumn(leftInfo, 0);
            row.Children.Add(leftInfo);

            Border btnBackClean = new Border
            {
                CornerRadius = new CornerRadius(11),
                Background = Brushes.White,
                BorderBrush = new SolidColorBrush(Color.FromRgb(0xD6, 0xD3, 0xCE)),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(11, 3.5, 11, 3.5),
                Cursor = Cursors.Hand
            };
            btnBackClean.Child = new TextBlock
            {
                Text = "← 返回一键清理舱",
                FontSize = 11.3,
                FontWeight = FontWeights.SemiBold,
                Foreground = BrInkPrimary
            };
            btnBackClean.MouseEnter += delegate { btnBackClean.Background = BrCrimsonSoft; btnBackClean.BorderBrush = BrCrimson; };
            btnBackClean.MouseLeave += delegate { btnBackClean.Background = Brushes.White; btnBackClean.BorderBrush = new SolidColorBrush(Color.FromRgb(0xD6, 0xD3, 0xCE)); };
            btnBackClean.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                SwitchNavPage("CLEAN");
            };
            Grid.SetColumn(btnBackClean, 1);
            row.Children.Add(btnBackClean);

            bar.Child = row;
            return bar;
        }

        private UIElement BuildWhiteTopBar()
        {
            Grid top = new Grid { Background = Brushes.Transparent };
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(224) });
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            // 左首：纸面覆盖推拉快捷胶囊 (配合左边缘拖拽条，可一键向左铺开覆盖中间栏)
            Border btnSheetToggle = new Border
            {
                Height = 34,
                CornerRadius = new CornerRadius(17),
                Background = BrSoftGrey,
                Padding = new Thickness(12, 0, 12, 0),
                Margin = new Thickness(0, 0, 8, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Cursor = Cursors.Hand
            };
            _txtSheetTogglePill = new TextBlock
            {
                Text = "◀ 铺开纸面",
                FontSize = 11.8,
                FontWeight = FontWeights.Medium,
                Foreground = BrInkSecondary,
                VerticalAlignment = VerticalAlignment.Center
            };
            btnSheetToggle.Child = _txtSheetTogglePill;
            btnSheetToggle.MouseEnter += delegate
            {
                btnSheetToggle.Background = new SolidColorBrush(Color.FromRgb(0xEA, 0xEA, 0xEE));
                _txtSheetTogglePill.Foreground = BrInkPrimary;
            };
            btnSheetToggle.MouseLeave += delegate
            {
                btnSheetToggle.Background = BrSoftGrey;
                _txtSheetTogglePill.Foreground = BrInkSecondary;
            };
            btnSheetToggle.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                TogglePaperSheetSpread();
            };
            Grid.SetColumn(btnSheetToggle, 0);
            top.Children.Add(btnSheetToggle);

            // 左侧清爽搜索框
            Border searchPill = new Border
            {
                Height = 34,
                CornerRadius = new CornerRadius(17),
                Background = BrSoftGrey,
                Padding = new Thickness(12, 0, 12, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid sg = new Grid();
            sg.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(20) });
            sg.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            sg.Children.Add(MakeStrokeIcon("M 9,4 A 5,5 0 1 0 14,9 A 5,5 0 0 0 9,4 Z M 13,13 L 16.5,16.5", Color.FromRgb(0x8E, 0x8E, 0x98)));

            _searchBox = new TextBox
            {
                BorderThickness = new Thickness(0),
                Background = Brushes.Transparent,
                VerticalContentAlignment = VerticalAlignment.Center,
                FontSize = 12.2,
                Foreground = BrInkPrimary,
                Text = ""
            };
            TextBlock placeholder = new TextBlock
            {
                Text = "搜索清理项或路径...",
                FontSize = 12.2,
                Foreground = BrInkMuted,
                VerticalAlignment = VerticalAlignment.Center,
                IsHitTestVisible = false,
                Margin = new Thickness(2, 0, 0, 0)
            };
            _searchBox.TextChanged += delegate
            {
                _searchKeyword = (_searchBox.Text ?? "").Trim();
                placeholder.Visibility = string.IsNullOrEmpty(_searchBox.Text) ? Visibility.Visible : Visibility.Collapsed;
                RebuildWorkbenchList();
            };
            Grid.SetColumn(_searchBox, 1);
            Grid.SetColumn(placeholder, 1);
            sg.Children.Add(placeholder);
            sg.Children.Add(_searchBox);
            searchPill.Child = sg;
            Grid.SetColumn(searchPill, 1);
            top.Children.Add(searchPill);

            // 中间纯白安全拖拽条 (绝不覆盖右侧按钮！)
            Border dragSpacer = new Border { Background = Brushes.Transparent };
            dragSpacer.MouseLeftButtonDown += OnSafeDragAreaDown;
            Grid.SetColumn(dragSpacer, 2);
            top.Children.Add(dragSpacer);

            // 右侧：实机 C: 盘 / 演练靶场 双态胶囊 + 窗口控制键
            StackPanel rightTools = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

            Border scopeWrap = new Border
            {
                Height = 32,
                CornerRadius = new CornerRadius(16),
                Background = BrSoftGrey,
                Padding = new Thickness(3),
                Margin = new Thickness(0, 0, 12, 0)
            };
            StackPanel scopeRow = new StackPanel { Orientation = Orientation.Horizontal };

            _btnScopeLive = new Border
            {
                CornerRadius = new CornerRadius(13),
                Padding = new Thickness(12, 0, 12, 0),
                Background = BrInkPrimary,
                Cursor = Cursors.Hand
            };
            StackPanel liveInner = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            liveInner.Children.Add(new Border
            {
                Width = 6,
                Height = 6,
                CornerRadius = new CornerRadius(3),
                Background = BrCrimson,
                Margin = new Thickness(0, 0, 6, 0)
            });
            _txtScopeLive = new TextBlock
            {
                Text = "实机 C: 盘",
                FontSize = 11.8,
                FontWeight = FontWeights.SemiBold,
                Foreground = Brushes.White,
                VerticalAlignment = VerticalAlignment.Center
            };
            liveInner.Children.Add(_txtScopeLive);
            _btnScopeLive.Child = liveInner;
            _btnScopeLive.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                if (_currentScope != ExecutionScope.LiveAuthorized)
                {
                    _currentScope = ExecutionScope.LiveAuthorized;
                    RefreshScopeSwitchVisuals();
                    TriggerScanAsync(ExecutionScope.LiveAuthorized, false);
                }
            };

            _btnScopeSandbox = new Border
            {
                CornerRadius = new CornerRadius(13),
                Padding = new Thickness(12, 0, 12, 0),
                Background = Brushes.Transparent,
                Cursor = Cursors.Hand
            };
            _txtScopeSandbox = new TextBlock
            {
                Text = "演练靶场",
                FontSize = 11.8,
                Foreground = BrInkSecondary,
                VerticalAlignment = VerticalAlignment.Center
            };
            _btnScopeSandbox.Child = _txtScopeSandbox;
            _btnScopeSandbox.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                if (_currentScope != ExecutionScope.SandboxTargetRange)
                {
                    _currentScope = ExecutionScope.SandboxTargetRange;
                    RefreshScopeSwitchVisuals();
                    TriggerScanAsync(ExecutionScope.SandboxTargetRange, false);
                }
            };

            scopeRow.Children.Add(_btnScopeLive);
            scopeRow.Children.Add(_btnScopeSandbox);
            scopeWrap.Child = scopeRow;

            _btnCancelScan = new Border
            {
                Height = 28,
                CornerRadius = new CornerRadius(14),
                Background = BrCrimsonSoft,
                BorderBrush = BrCrimson,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(11, 0, 11, 0),
                Margin = new Thickness(0, 0, 8, 0),
                Cursor = Cursors.Hand,
                Visibility = Visibility.Collapsed
            };
            _btnCancelScan.Child = new TextBlock
            {
                Text = "✕ 取消扫描",
                FontSize = 11.4,
                FontWeight = FontWeights.SemiBold,
                Foreground = BrCrimson,
                VerticalAlignment = VerticalAlignment.Center
            };
            _btnCancelScan.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                _engine.RequestCancelScan();
                _btnCancelScan.Visibility = Visibility.Collapsed;
                if (_txtHeroSubCaption != null)
                    _txtHeroSubCaption.Text = "正在收尾并保留已检出项...";
            };
            _btnTopUpdatePill = new Border
            {
                Height = 28,
                CornerRadius = new CornerRadius(14),
                Background = BrCrimsonSoft,
                BorderBrush = BrCrimson,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(11, 0, 11, 0),
                Margin = new Thickness(0, 0, 8, 0),
                Cursor = Cursors.Hand,
                Visibility = Visibility.Collapsed
            };
            _txtTopUpdatePill = new TextBlock
            {
                Text = "↑ 发现新版本 · 点击 1 秒升级",
                FontSize = 11.2,
                FontWeight = FontWeights.SemiBold,
                Foreground = BrCrimson,
                VerticalAlignment = VerticalAlignment.Center
            };
            _btnTopUpdatePill.Child = _txtTopUpdatePill;
            _btnTopUpdatePill.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                PromptAndExecuteSelfUpdate(_pendingUpdateInfo);
            };
            rightTools.Children.Add(_btnTopUpdatePill);
            rightTools.Children.Add(_btnCancelScan);
            rightTools.Children.Add(scopeWrap);

            Border btnMin = MakeWindowBtn("M 5.5,10 H 14.5", false);
            btnMin.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; WindowState = WindowState.Minimized; };
            rightTools.Children.Add(btnMin);

            Border btnMax = MakeWindowBtn("M 5.5,5.5 H 14.5 V 14.5 H 5.5 Z", false);
            _pathMaxRestoreIcon = btnMax.Child as Path;
            btnMax.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                WindowState = (WindowState == WindowState.Maximized) ? WindowState.Normal : WindowState.Maximized;
            };
            rightTools.Children.Add(btnMax);

            Border btnClose = MakeWindowBtn("M 6,6 L 14,14 M 14,6 L 6,14", true);
            btnClose.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; Close(); };
            rightTools.Children.Add(btnClose);

            Grid.SetColumn(rightTools, 3);
            top.Children.Add(rightTools);

            RefreshScopeSwitchVisuals();
            return top;
        }

        private void RefreshScopeSwitchVisuals()
        {
            bool isLive = (_currentScope != ExecutionScope.SandboxTargetRange);
            _btnScopeLive.Background = isLive ? BrInkPrimary : Brushes.Transparent;
            _txtScopeLive.Foreground = isLive ? Brushes.White : BrInkSecondary;
            _txtScopeLive.FontWeight = isLive ? FontWeights.SemiBold : FontWeights.Normal;

            _btnScopeSandbox.Background = !isLive ? BrInkPrimary : Brushes.Transparent;
            _txtScopeSandbox.Foreground = !isLive ? Brushes.White : BrInkSecondary;
            _txtScopeSandbox.FontWeight = !isLive ? FontWeights.SemiBold : FontWeights.Normal;
        }

        private Border MakeWindowBtn(string geom, bool isClose)
        {
            Border b = new Border
            {
                Width = 30,
                Height = 30,
                CornerRadius = new CornerRadius(15),
                Background = Brushes.Transparent,
                Cursor = Cursors.Hand,
                Margin = new Thickness(2, 0, 0, 0),
                Child = MakeStrokeIcon(geom, Color.FromRgb(0x52, 0x52, 0x5B))
            };
            b.MouseEnter += delegate
            {
                b.Background = isClose ? BrCrimson : BrSoftGrey;
                Path p = b.Child as Path;
                if (p != null) p.Stroke = isClose ? Brushes.White : BrInkPrimary;
            };
            b.MouseLeave += delegate
            {
                b.Background = Brushes.Transparent;
                Path p = b.Child as Path;
                if (p != null) p.Stroke = new SolidColorBrush(Color.FromRgb(0x52, 0x52, 0x5B));
            };
            return b;
        }

        /// <summary>
        /// 上半部分双栏核心：左侧大号数值 + 7柱红灰圆角柱状图；右侧动态粉碎粒子舱 + 绯红长按胶囊按钮
        /// </summary>
        private UIElement BuildUpperHeroSplit()
        {
            Grid split = new Grid { Margin = new Thickness(0, 10, 0, 10) };
            split.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.08, GridUnitType.Star) });
            split.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(24) });
            split.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.96, GridUnitType.Star) });

            // 左半：待释放大字 + 7柱红灰胶囊柱状图 (复刻参考图 897.00 + Mon~Sun 红柱图)
            Grid leftChart = new Grid();
            leftChart.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            leftChart.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            leftChart.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            _txtHeroSubCaption = new TextBlock
            {
                Text = "开源全量共识规则正在扫描...",
                FontSize = 10.8,
                Foreground = BrInkMuted
            };
            Grid.SetRow(_txtHeroSubCaption, 0);
            leftChart.Children.Add(_txtHeroSubCaption);

            _txtHeroSelectedBig = new TextBlock
            {
                Text = "0.00 MB",
                FontSize = 25.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = BrInkPrimary,
                Margin = new Thickness(0, 2, 0, 8)
            };
            Grid.SetRow(_txtHeroSelectedBig, 1);
            leftChart.Children.Add(_txtHeroSelectedBig);

            UniformGrid barsGrid = new UniformGrid { Columns = 7, Rows = 1, Margin = new Thickness(0, 2, 12, 0) };
            string[] labels = new string[] { "系统", "浏览", "包管", "IDE", "办公", "安装", "压实" };
            for (int i = 0; i < 7; i++)
            {
                Grid colItem = new Grid { Margin = new Thickness(0, 0, 8, 0) };
                colItem.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
                colItem.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

                Border greyTrack = new Border
                {
                    Width = 22,
                    Height = 68,
                    CornerRadius = new CornerRadius(6),
                    Background = new SolidColorBrush(Color.FromRgb(0xED, 0xED, 0xF0)),
                    VerticalAlignment = VerticalAlignment.Bottom,
                    HorizontalAlignment = HorizontalAlignment.Left,
                    ClipToBounds = true
                };

                Border redFill = new Border
                {
                    Width = 22,
                    Height = 8,
                    CornerRadius = new CornerRadius(6),
                    Background = BrCrimson,
                    VerticalAlignment = VerticalAlignment.Bottom
                };
                _chartBars[i] = redFill;
                greyTrack.Child = redFill;

                TextBlock valTip = new TextBlock { Visibility = Visibility.Collapsed };
                _chartVals[i] = valTip;

                Grid.SetRow(greyTrack, 0);
                colItem.Children.Add(greyTrack);

                TextBlock lbl = new TextBlock
                {
                    Text = labels[i],
                    Width = 24,
                    TextAlignment = TextAlignment.Center,
                    HorizontalAlignment = HorizontalAlignment.Left,
                    FontSize = 10.5,
                    Foreground = BrInkMuted,
                    Margin = new Thickness(-1, 5, 0, 0)
                };
                Grid.SetRow(lbl, 1);
                colItem.Children.Add(lbl);

                barsGrid.Children.Add(colItem);
            }
            Grid.SetRow(barsGrid, 2);
            leftChart.Children.Add(barsGrid);
            Grid.SetColumn(leftChart, 0);
            split.Children.Add(leftChart);

            // 右半：通道选择标签 + 60fps 动态粉碎黑曜舱 + 绯红长按粉碎胶囊按钮 (复刻参考图右侧 Withdraw + Review 红按钮)
            Grid rightCtrl = new Grid();
            rightCtrl.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            rightCtrl.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            rightCtrl.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            StackPanel modeHeader = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 8) };
            _tabModeVault = new TextBlock
            {
                Text = "跨盘后悔舱保护 (可撤回)",
                FontSize = 11.4,
                FontWeight = FontWeights.SemiBold,
                Foreground = BrInkPrimary,
                Cursor = Cursors.Hand,
                Margin = new Thickness(0, 0, 16, 0)
            };
            _tabModeDirect = new TextBlock
            {
                Text = "直接物理粉碎",
                FontSize = 11.4,
                Foreground = BrInkMuted,
                Cursor = Cursors.Hand
            };
            _tabModeVault.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                string chkVaultRoot;
                long chkVaultFree;
                string chkVaultWhy;
                _hasSecondaryVaultDrive = CleanEngine.CheckCrossDriveVaultReadiness(_currentScope, _currentReport != null ? _currentReport.ScopeRoot : null, 0L, out chkVaultRoot, out chkVaultFree, out chkVaultWhy);
                if (!_hasSecondaryVaultDrive)
                {
                    _useSafeVaultMode = false;
                    RefreshModeTabVisuals();
                    SwitchNavPage("VAULT");
                    return;
                }
                _useSafeVaultMode = true;
                RefreshModeTabVisuals();
                UpdateDriveAndSummaryVisuals();
            };
            _tabModeDirect.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                _useSafeVaultMode = false;
                RefreshModeTabVisuals();
                UpdateDriveAndSummaryVisuals();
            };
            modeHeader.Children.Add(_tabModeVault);
            modeHeader.Children.Add(_tabModeDirect);
            Grid.SetRow(modeHeader, 0);
            rightCtrl.Children.Add(modeHeader);

            _kineticChamber = new KineticCrimsonChamber { Margin = new Thickness(0, 0, 0, 10) };
            Grid.SetRow(_kineticChamber, 1);
            rightCtrl.Children.Add(_kineticChamber);

            Grid actionRow = new Grid();
            actionRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            actionRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            _btnUndoVault = new Border
            {
                Height = 40,
                CornerRadius = new CornerRadius(20),
                Background = BrSoftGrey,
                BorderBrush = new SolidColorBrush(Color.FromRgb(0xD4, 0xD4, 0xD8)),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(14, 0, 14, 0),
                Margin = new Thickness(0, 0, 8, 0),
                Cursor = Cursors.Hand,
                Visibility = Visibility.Collapsed
            };
            _btnUndoVault.Child = new TextBlock
            {
                Text = "撤回归位",
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Foreground = BrInkPrimary,
                VerticalAlignment = VerticalAlignment.Center
            };
            _btnUndoVault.MouseLeftButtonDown += OnUndoVaultClick;
            Grid.SetColumn(_btnUndoVault, 0);
            actionRow.Children.Add(_btnUndoVault);

            _btnHoldCrimson = new Border
            {
                Height = 40,
                CornerRadius = new CornerRadius(20),
                Background = BrCrimson,
                ClipToBounds = true,
                Cursor = Cursors.Hand,
                RenderTransformOrigin = new Point(0.5, 0.5),
                RenderTransform = new ScaleTransform(1.0, 1.0)
            };
            Grid holdInner = new Grid();
            _holdProgressFill = new Border
            {
                HorizontalAlignment = HorizontalAlignment.Left,
                Width = 0,
                Background = BrCrimsonDark
            };
            holdInner.Children.Add(_holdProgressFill);

            StackPanel holdTextRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                IsHitTestVisible = false
            };
            holdTextRow.Children.Add(new Path
            {
                Data = Geometry.Parse("M 7.5,1.5 L 3,7.8 H 6.8 L 5.8,13.5 L 11,6.8 H 7.2 Z"),
                Fill = Brushes.White,
                Width = 12,
                Height = 14,
                Stretch = Stretch.Uniform,
                Margin = new Thickness(0, 0, 6, 0)
            });
            _txtHoldAction = new TextBlock
            {
                Text = "一键放心清理",
                FontSize = 12.8,
                FontWeight = FontWeights.SemiBold,
                Foreground = Brushes.White
            };
            holdTextRow.Children.Add(_txtHoldAction);
            holdInner.Children.Add(holdTextRow);

            _btnHoldCrimson.Child = holdInner;
            _btnHoldCrimson.MouseLeftButtonDown += OnHoldButtonDown;
            _btnHoldCrimson.MouseLeftButtonUp += OnHoldButtonUp;
            _btnHoldCrimson.MouseLeave += OnHoldButtonLeave;
            Grid.SetColumn(_btnHoldCrimson, 1);
            actionRow.Children.Add(actionRow.Children.Count >= 0 ? _btnHoldCrimson : _btnHoldCrimson);

            Grid.SetRow(actionRow, 2);
            rightCtrl.Children.Add(actionRow);

            Grid.SetColumn(rightCtrl, 2);
            split.Children.Add(rightCtrl);

            return split;
        }

        private void RefreshModeTabVisuals()
        {
            if (_tabModeVault == null || _tabModeDirect == null) return;
            _tabModeVault.Text = _hasSecondaryVaultDrive
                ? "跨盘后悔舱保护 (可撤回)"
                : "后悔舱保护 (需 D 盘/外接盘)";
            _tabModeVault.FontWeight = _useSafeVaultMode ? FontWeights.SemiBold : FontWeights.Normal;
            _tabModeVault.Foreground = _useSafeVaultMode ? BrInkPrimary : BrInkMuted;

            _tabModeDirect.FontWeight = !_useSafeVaultMode ? FontWeights.SemiBold : FontWeights.Normal;
            _tabModeDirect.Foreground = !_useSafeVaultMode ? BrCrimson : BrInkMuted;
        }

        /// <summary>
        /// 中腰三联哑光黑指标卡 (复刻参考图 38,935 / 6,894 / 935 三张深黑圆角卡)
        /// </summary>
        private UIElement BuildThreeBlackCards()
        {
            UniformGrid row = new UniformGrid { Columns = 3, Rows = 1, Margin = new Thickness(0, 0, 0, 8) };

            Border c1 = MakeBlackMetricCard("S + A 共识安全必清", out _txtCardSafeVal, out _txtCardSafeSub, Color.FromRgb(0x30, 0x1B, 0x1D), new Thickness(0, 0, 8, 0));
            c1.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                _activeNavPage = "CLEAN";
                _activeGradeFilter = "ALL";
                RefreshGradePillVisuals();
                ApplyRecommendedSafeSelection();
            };

            Border c2 = MakeBlackMetricCard("B 级审慎高收益项", out _txtCardCautiousVal, out _txtCardCautiousSub, Color.FromRgb(0x28, 0x22, 0x18), new Thickness(4, 0, 4, 0));
            c2.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                SwitchNavPage("CLEAN");
                _activeGradeFilter = "B";
                RefreshGradePillVisuals();
                RebuildWorkbenchList();
            };

            Border c3 = MakeBlackMetricCard("大目录搬家与释放", out _txtCardLabVal, out _txtCardLabSub, Color.FromRgb(0x1D, 0x23, 0x2D), new Thickness(8, 0, 0, 0));
            c3.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                SwitchNavPage("LAB");
            };

            row.Children.Add(c1);
            row.Children.Add(c2);
            row.Children.Add(c3);
            return row;
        }

        private Border MakeBlackMetricCard(string label, out TextBlock valBlock, out TextBlock subBlock, Color cornerTint, Thickness margin)
        {
            LinearGradientBrush bg = new LinearGradientBrush();
            bg.StartPoint = new Point(0, 0);
            bg.EndPoint = new Point(1, 1);
            bg.GradientStops.Add(new GradientStop(Color.FromRgb(0x18, 0x18, 0x1C), 0.0));
            bg.GradientStops.Add(new GradientStop(cornerTint, 1.0));
            bg.Freeze();

            Border card = new Border
            {
                CornerRadius = new CornerRadius(14),
                Background = bg,
                Margin = margin,
                Padding = new Thickness(14, 10, 14, 10),
                Cursor = Cursors.Hand
            };

            Grid g = new Grid();
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            Grid r0 = new Grid();
            r0.Children.Add(new TextBlock
            {
                Text = label,
                FontSize = 10.5,
                Foreground = new SolidColorBrush(Color.FromRgb(0xA1, 0xA1, 0xAA))
            });
            subBlock = new TextBlock
            {
                Text = "",
                FontSize = 10.0,
                Foreground = new SolidColorBrush(Color.FromRgb(0xFC, 0xA5, 0xA5)),
                HorizontalAlignment = HorizontalAlignment.Right
            };
            r0.Children.Add(subBlock);
            Grid.SetRow(r0, 0);
            g.Children.Add(r0);

            valBlock = new TextBlock
            {
                Text = "--",
                FontSize = 16.0,
                FontWeight = FontWeights.SemiBold,
                Foreground = Brushes.White,
                VerticalAlignment = VerticalAlignment.Bottom
            };
            Grid.SetRow(valBlock, 1);
            g.Children.Add(valBlock);

            card.Child = g;
            return card;
        }

        private UIElement BuildListSectionHeader()
        {
            Border b = new Border
            {
                BorderBrush = BrDivider,
                BorderThickness = new Thickness(0, 0, 0, 1),
                Padding = new Thickness(2, 3, 4, 5)
            };
            Grid g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            _txtWorkbenchHeader = new TextBlock
            {
                Text = "清理清单",
                FontSize = 12.2,
                FontWeight = FontWeights.SemiBold,
                Foreground = BrInkPrimary,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(_txtWorkbenchHeader, 0);
            g.Children.Add(_txtWorkbenchHeader);

            _txtSelectedScoreBreakdown = new TextBlock
            {
                Text = "",
                FontSize = 10.6,
                Foreground = BrInkMuted,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            Grid.SetColumn(_txtSelectedScoreBreakdown, 2);
            g.Children.Add(_txtSelectedScoreBreakdown);
            b.Child = g;
            return b;
        }

        private void OnSafeDragAreaDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton == MouseButton.Left && e.ButtonState == MouseButtonState.Pressed && e.ClickCount == 1)
            {
                e.Handled = true;
                BeginSmoothWindowDrag();
            }
        }

        private void TriggerScanAsync(ExecutionScope scope, bool reseedSandbox)
        {
            if (_isScanning) return;
            _isScanning = true;
            if (_scanOrbBtn != null)
                _scanOrbBtn.SetScanning(true);
            if (_btnCancelScan != null)
                _btnCancelScan.Visibility = Visibility.Visible;

            _txtHeroSubCaption.Text = scope == ExecutionScope.SandboxTargetRange
                ? "正在扫描隔离演练靶场..."
                : "正在多线程扫描本机 C: 盘全量开源白名单...";

            Stopwatch spinWatch = Stopwatch.StartNew();
            Task.Run(delegate
            {
                if (scope == ExecutionScope.SandboxTargetRange && reseedSandbox)
                {
                    CleanEngine.SeedTargetRange(CleanEngine.GetDefaultSandboxRangeRoot());
                }
                ScanReport rep = _engine.Scan(scope, CleanEngine.GetDefaultSandboxRangeRoot());
                bool wasCancelled = Win32Native.ScanCancelRequested;

                // 保证用户点击扫描球时具备饱满顺滑的顺时针涡流反馈（不阻塞 UI 帧率）
                long elapsedMs = spinWatch.ElapsedMilliseconds;
                if (!wasCancelled && elapsedMs < 880)
                {
                    Thread.Sleep((int)(880 - elapsedMs));
                }

                Dispatcher.BeginInvoke(new Action(delegate
                {
                    _isScanning = false;
                    if (_scanOrbBtn != null)
                        _scanOrbBtn.SetScanning(false);
                    if (_btnCancelScan != null)
                        _btnCancelScan.Visibility = Visibility.Collapsed;
                    ApplyScanReport(rep);
                    if (wasCancelled && _txtHeroSubCaption != null)
                        _txtHeroSubCaption.Text = "已按需取消深度扫描 · 当前展示已检出的安全白名单项";
                }));
            });
        }

        public void RunSynchronousScan(ExecutionScope scope)
        {
            _currentScope = scope;
            RefreshScopeSwitchVisuals();
            ScanReport rep = _engine.Scan(scope, CleanEngine.GetDefaultSandboxRangeRoot());
            ApplyScanReport(rep);
        }

        private void ApplyScanReport(ScanReport rep)
        {
            _currentReport = rep;
            _selectedCandidate = (rep.Candidates.Count > 0) ? rep.Candidates[0] : null;
            if (rep.Scope == ExecutionScope.SandboxTargetRange)
                _lastVaultManifestPath = null;

            UpdateDriveAndSummaryVisuals();
            RebuildWorkbenchList();
            UpdateSelectedScoreText();
        }

        private void UpdateDriveAndSummaryVisuals()
        {
            if (_currentReport == null) return;

            long total = Math.Max(1L, _currentReport.DriveTotalBytes);
            long free = Math.Max(0L, _currentReport.DriveFreeBytes);
            long used = Math.Max(0L, total - free);
            double pct = (double)used / (double)total * 100.0;

            _txtDriveFreeBig.Text = ByteFormatter.Format(free) + " 可用";

            string vaultHint = !string.IsNullOrEmpty(_currentReport.VaultDriveName)
                ? string.Format("后悔舱 {0} 空闲 {1}", _currentReport.VaultDriveName.TrimEnd('\\'), ByteFormatter.Format(_currentReport.VaultDriveFreeBytes))
                : "本机安全隔离舱就绪";
            _txtDriveMeta.Text = string.Format("共 {0}  ·  {1}", ByteFormatter.Format(total), vaultHint);

            long selectedBytes = 0;
            int selectedCount = 0;
            long totalFoundCleanable = 0;
            int totalFoundFiles = 0;

            long safeSABytes = 0;
            int safeSACount = 0;
            long cautiousBBytes = 0;
            int cautiousBCount = 0;

            long qSysBrw = 0, qPkgWof = 0, qImInst = 0, qIde = 0;
            long[] domainBytes = new long[7]; // SYS, BRW, PKG, IDE, IM, INST, WOF

            for (int i = 0; i < _currentReport.Candidates.Count; i++)
            {
                ScanCandidate c = _currentReport.Candidates[i];
                if (c.IsLocked || c.IsExecuted) continue;

                long b = c.EffectiveSaveBytes;
                totalFoundCleanable += b;
                totalFoundFiles += c.FileCount;

                if (c.IsChecked)
                {
                    selectedBytes += b;
                    selectedCount++;
                }

                if (c.Score.Grade == SwiftGrade.S || c.Score.Grade == SwiftGrade.A)
                {
                    safeSABytes += b;
                    safeSACount++;
                }
                else if (c.Score.Grade == SwiftGrade.B)
                {
                    cautiousBBytes += b;
                    cautiousBCount++;
                }

                switch (c.DomainKey)
                {
                    case "SYS": domainBytes[0] += b; qSysBrw += b; break;
                    case "BRW": domainBytes[1] += b; qSysBrw += b; break;
                    case "PKG": domainBytes[2] += b; qPkgWof += b; break;
                    case "IDE": domainBytes[3] += b; qIde += b; break;
                    case "IM":  domainBytes[4] += b; qImInst += b; break;
                    case "INST": domainBytes[5] += b; qImInst += b; break;
                    case "WOF": domainBytes[6] += b; qPkgWof += b; break;
                }
            }

            _quadValues[0].Text = ByteFormatter.Format(qSysBrw);
            _quadValues[1].Text = ByteFormatter.Format(qPkgWof);
            _quadValues[2].Text = ByteFormatter.Format(qImInst);
            _quadValues[3].Text = ByteFormatter.Format(qIde);

            long maxBar = 1;
            for (int i = 0; i < 7; i++)
                if (domainBytes[i] > maxBar) maxBar = domainBytes[i];

            for (int i = 0; i < 7; i++)
            {
                double h = domainBytes[i] <= 0 ? 4.0 : Math.Max(10.0, ((double)domainBytes[i] / (double)maxBar) * 66.0);
                _chartBars[i].Height = h;
                _chartBars[i].Background = domainBytes[i] > 0 ? BrCrimson : new SolidColorBrush(Color.FromRgb(0xD4, 0xD4, 0xD8));
            }

            // 双段式 C 盘容量预测进度条（实红 = 清理后剩余占用，琥珀金 = 即将腾出空间）
            long postUsed = Math.Max(0L, used - selectedBytes);
            double postPct = (double)postUsed / (double)total * 100.0;
            double totalBarW = Math.Max(14.0, Math.Min(236.0, (pct / 100.0) * 236.0));
            double saveBarW = selectedBytes > 0 ? Math.Max(5.0, Math.Min(totalBarW - 8.0, ((double)selectedBytes / (double)total) * 236.0)) : 0.0;
            _barDriveFill.Width = Math.Max(8.0, totalBarW - saveBarW);
            _barDriveFill.CornerRadius = saveBarW > 0.5 ? new CornerRadius(2.5, 0, 0, 2.5) : new CornerRadius(2.5);
            _barDriveForecast.Width = saveBarW;
            _txtDriveUsedPct.Text = selectedBytes > 104857600L
                ? string.Format("已用 {0:F1}% → {1:F1}%", pct, postPct)
                : string.Format("已用 {0:F1}%", pct);

            _txtHeroSelectedBig.Text = ByteFormatter.Format(selectedBytes);
            _txtHeroSubCaption.Text = string.Format(
                "检出 {0}  ·  已选 {1} 项",
                ByteFormatter.Format(totalFoundCleanable),
                selectedCount);

            _txtCardSafeVal.Text = ByteFormatter.Format(safeSABytes);
            _txtCardSafeSub.Text = safeSACount + " 项推荐";

            _txtCardCautiousVal.Text = ByteFormatter.Format(cautiousBBytes);
            _txtCardCautiousSub.Text = cautiousBCount > 0 ? (cautiousBCount + " 项待确认") : "0 项";

            long labPotential = 0;
            for (int i = 0; i < _currentReport.StructuralAdvices.Count; i++)
                labPotential += _currentReport.StructuralAdvices[i].PotentialSaveBytes;

            _txtCardLabVal.Text = labPotential > 0 ? ByteFormatter.Format(labPotential) : "就绪";
            _txtCardLabSub.Text = _currentReport.StructuralAdvices.Count > 0
                ? (_currentReport.StructuralAdvices.Count + " 项可迁移释放")
                : "点击查看";

            _kineticChamber.SyncCandidates(_currentReport.Candidates, selectedBytes);
            bool hasVault = !string.IsNullOrEmpty(_lastVaultManifestPath) || (_currentReport.VaultBatches != null && _currentReport.VaultBatches.Count > 0);
            _btnUndoVault.Visibility = hasVault ? Visibility.Visible : Visibility.Collapsed;

            if (selectedBytes > 0)
            {
                _txtHoldAction.Text = (_useSafeVaultMode ? "一键放心清理  " : "按住直接清理  ") + ByteFormatter.Format(selectedBytes);
                _btnHoldCrimson.Opacity = 1.0;
            }
            else
            {
                _txtHoldAction.Text = _currentReport.Scope == ExecutionScope.SandboxTargetRange ? "重置演练靶场" : "重新扫描 C: 盘";
                _btnHoldCrimson.Opacity = 0.92;
            }
            if (_txtSubPageSummary != null)
            {
                _txtSubPageSummary.Text = string.Format(
                    "C: 盘当前可用 {0}  ·  白名单可安心释放 {1}（{2} 项已备妥）  ·  后悔仓实时守护中",
                    ByteFormatter.Format(free),
                    ByteFormatter.Format(safeSABytes),
                    safeSACount);
            }
        }

        private void ApplyRecommendedSafeSelection()
        {
            if (_currentReport == null) return;
            for (int i = 0; i < _currentReport.Candidates.Count; i++)
            {
                ScanCandidate c = _currentReport.Candidates[i];
                if (!c.IsLocked && !c.IsExecuted)
                {
                    c.IsChecked = (c.Score.Grade == SwiftGrade.S || c.Score.Grade == SwiftGrade.A);
                }
            }
            UpdateDriveAndSummaryVisuals();
            RebuildWorkbenchList();
        }

        private void RebuildWorkbenchList()
        {
            HideClickDetailCard();
            if (_listHost == null || _currentReport == null) return;
            _listHost.Children.Clear();

            if (_activeNavPage == "RADAR")
            {
                BuildRadarDuplicateView();
                return;
            }

            if (_activeNavPage == "LAB")
            {
                BuildStructuralLabView();
                return;
            }

            if (_activeNavPage == "VAULT" || _activeNavPage == "LOCK")
            {
                BuildVaultAndLockView();
                return;
            }

            string filterDesc = "清理清单";
            if (_activeGradeFilter == "S") filterDesc = "S 必清项";
            else if (_activeGradeFilter == "A") filterDesc = "A 推荐项";
            else if (_activeGradeFilter == "B") filterDesc = "B 审慎项";
            else if (_activeGradeFilter == "L") filterDesc = "L 免碰项";
            List<ScanCandidate> filtered = new List<ScanCandidate>();
            for (int i = 0; i < _currentReport.Candidates.Count; i++)
            {
                ScanCandidate c = _currentReport.Candidates[i];
                if (_activeNavPage == "CLEAN")
                {
                    if (_activeGradeFilter == "S" && c.Score.Grade != SwiftGrade.S) continue;
                    if (_activeGradeFilter == "A" && c.Score.Grade != SwiftGrade.A) continue;
                    if (_activeGradeFilter == "B" && c.Score.Grade != SwiftGrade.B) continue;
                    if (_activeGradeFilter == "L" && c.Score.Grade != SwiftGrade.L) continue;

                    if (!string.IsNullOrEmpty(_activeQuadrantFilter))
                    {
                        if (_activeQuadrantFilter == "SYS_BRW" && c.DomainKey != "SYS" && c.DomainKey != "BRW") continue;
                        if (_activeQuadrantFilter == "PKG_WOF" && c.DomainKey != "PKG" && c.DomainKey != "WOF") continue;
                        if (_activeQuadrantFilter == "IM_INST" && c.DomainKey != "IM" && c.DomainKey != "INST") continue;
                        if (_activeQuadrantFilter == "IDE" && c.DomainKey != "IDE") continue;
                    }
                }

                if (!string.IsNullOrEmpty(_searchKeyword))
                {
                    string kw = _searchKeyword.ToLowerInvariant();
                    bool hit = (c.ShortTitle != null && c.ShortTitle.ToLowerInvariant().IndexOf(kw) >= 0) ||
                               (c.FullPath != null && c.FullPath.ToLowerInvariant().IndexOf(kw) >= 0) ||
                               (c.VerifiedSources != null && c.VerifiedSources.ToLowerInvariant().IndexOf(kw) >= 0);
                    if (!hit) continue;
                }

                filtered.Add(c);
            }

            _txtWorkbenchHeader.Text = string.Format("{0} · {1} 项", filterDesc, filtered.Count);
            if (!string.IsNullOrEmpty(_currentReport.ReverseVerifySummary))
            {
                _txtSelectedScoreBreakdown.Foreground = Freeze(new SolidColorBrush(Color.FromRgb(0x16, 0x65, 0x34)));
                _txtSelectedScoreBreakdown.Text = string.Format("{0} · {1:F1}s", _currentReport.ReverseVerifySummary, _currentReport.ElapsedMs / 1000.0);
            }
            else
            {
                _txtSelectedScoreBreakdown.Text = "";
            }

            for (int i = 0; i < filtered.Count; i++)
            {
                ScanCandidate item = filtered[i];
                _listHost.Children.Add(BuildCandidateRow(item));
                if (!item.IsLocked && string.Equals(_expandedCandidateId, item.Id, StringComparison.Ordinal))
                {
                    _listHost.Children.Add(BuildCandidateFileDrawer(item));
                }
            }
        }

        private static string BuildConciseFocusSubtitle(ScanCandidate cand)
        {
            if (cand.IsExecuted)
                return string.IsNullOrEmpty(cand.ExecutedBadge) ? "已释放 · 可从后悔舱一键归位" : cand.ExecutedBadge;
            if (cand.IsLocked || cand.Score.Grade == SwiftGrade.L)
                return "核心资产保护 · 100% 免碰铁锁";

            string rid = cand.RuleId ?? "";
            if (rid.IndexOf("WOF", StringComparison.OrdinalIgnoreCase) >= 0)
                return "系统内核无损压缩 · 不删任何原文件";
            if (rid.IndexOf("TEMP", StringComparison.OrdinalIgnoreCase) >= 0)
                return "自动避让运行中文件 · 零副作用秒清";
            if (rid.IndexOf("BROWSER", StringComparison.OrdinalIgnoreCase) >= 0 || rid.IndexOf("EDGE", StringComparison.OrdinalIgnoreCase) >= 0 || rid.IndexOf("CHROM", StringComparison.OrdinalIgnoreCase) >= 0)
                return "保留登录态、保存密码与全部书签";
            if (rid.IndexOf("WIN-UPDATE", StringComparison.OrdinalIgnoreCase) >= 0 || (rid.IndexOf("UPDATE", StringComparison.OrdinalIgnoreCase) >= 0 && rid.IndexOf("OS", StringComparison.OrdinalIgnoreCase) >= 0))
                return "仅清已安装补丁包 · 不影响系统更新与卸载";
            if (rid.IndexOf("THUMB", StringComparison.OrdinalIgnoreCase) >= 0 || rid.IndexOf("SHADER", StringComparison.OrdinalIgnoreCase) >= 0)
                return "仅清图像与着色器缓存 · 按需自动重建";
            if (rid.IndexOf("UPDATER", StringComparison.OrdinalIgnoreCase) >= 0 || rid.IndexOf("UPDATE-RESIDUAL", StringComparison.OrdinalIgnoreCase) >= 0)
                return "仅清升级后旧安装包 · 不影响当前软件";
            if (rid.IndexOf("PKG", StringComparison.OrdinalIgnoreCase) >= 0 || rid.IndexOf("NPM", StringComparison.OrdinalIgnoreCase) >= 0 || rid.IndexOf("PIP", StringComparison.OrdinalIgnoreCase) >= 0)
                return "仅清离线下载缓存 · 不碰工程源码";
            if (rid.IndexOf("NODE", StringComparison.OrdinalIgnoreCase) >= 0 || rid.IndexOf("RUST", StringComparison.OrdinalIgnoreCase) >= 0 || rid.IndexOf("PROJ", StringComparison.OrdinalIgnoreCase) >= 0)
                return "仅清沉睡工程产物 · 锁文件完整保留";
            if (rid.IndexOf("VSCODE", StringComparison.OrdinalIgnoreCase) >= 0 || rid.IndexOf("AGENT", StringComparison.OrdinalIgnoreCase) >= 0 || rid.IndexOf("CHAT", StringComparison.OrdinalIgnoreCase) >= 0)
                return "审慎归档历史冷会话 · 支持随时一键还原";
            if (rid.IndexOf("IM-CACHE", StringComparison.OrdinalIgnoreCase) >= 0 || rid.IndexOf("WECHAT", StringComparison.OrdinalIgnoreCase) >= 0)
                return "仅清预览缓存 · 聊天记录与文档铁锁保护";
            if (rid.IndexOf("DL-", StringComparison.OrdinalIgnoreCase) >= 0 || rid.IndexOf("INSTALLER", StringComparison.OrdinalIgnoreCase) >= 0)
                return "超30天旧安装包 · 默认不勾 · 可随时还原";

            string raw = !string.IsNullOrEmpty(cand.CautionBanner) ? cand.CautionBanner : (cand.SafetyPromise ?? "");
            int cutParen = raw.IndexOf('（');
            if (cutParen > 5) raw = raw.Substring(0, cutParen);
            int cutComma = raw.IndexOf('，');
            if (cutComma > 5 && cutComma <= 20) raw = raw.Substring(0, cutComma);
            if (raw.Length > 20) raw = raw.Substring(0, 20);
            return raw;
        }

        private static string BuildMinimalCountTag(ScanCandidate cand)
        {
            if (cand.IsLocked)
                return "免碰";
            if (cand.FileCount > 0)
                return string.Format("{0:N0} 项", cand.FileCount);
            return "";
        }

        private UIElement BuildCandidateRow(ScanCandidate cand)
        {
            bool isSel = (_selectedCandidate != null && _selectedCandidate.Id == cand.Id);
            Border row = new Border
            {
                CornerRadius = new CornerRadius(9),
                Background = isSel ? BrSoftGrey : Brushes.White,
                BorderBrush = BrDivider,
                BorderThickness = new Thickness(0, 0, 0, 1),
                Padding = new Thickness(9, 8.5, 10, 8.5),
                Opacity = cand.IsExecuted ? 0.54 : 1.0,
                Cursor = Cursors.Hand
            };

            Grid g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(26) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(60) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(84) });

            // Col 0: 勾选框或铁锁图标
            UIElement checkCell = BuildCheckCell(cand);
            Grid.SetColumn(checkCell, 0);
            g.Children.Add(checkCell);

            // Col 1: 黑灰红分级勋章
            Border gradePill = BuildGradeBadge(cand);
            Grid.SetColumn(gradePill, 1);
            g.Children.Add(gradePill);

            // Col 2: 精致紧凑桌面级字号主标题 + 极简项数微标
            StackPanel info = new StackPanel { Margin = new Thickness(6, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center };
            StackPanel line1 = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

            TextBlock titleTb = new TextBlock
            {
                Text = cand.ShortTitle,
                FontSize = 12.2,
                FontWeight = FontWeights.Medium,
                Foreground = BrInkPrimary,
                TextTrimming = TextTrimming.CharacterEllipsis,
                MaxWidth = 350
            };
            line1.Children.Add(titleTb);

            string countTag = BuildMinimalCountTag(cand);
            if (!string.IsNullOrEmpty(countTag))
            {
                line1.Children.Add(new TextBlock
                {
                    Text = countTag,
                    FontSize = 10.4,
                    Foreground = BrInkMuted,
                    Margin = new Thickness(7, 1, 0, 0),
                    VerticalAlignment = VerticalAlignment.Center
                });
            }
            if (cand.IsExecuted)
            {
                line1.Children.Add(new Border
                {
                    CornerRadius = new CornerRadius(4.5),
                    Background = BrCrimsonSoft,
                    Padding = new Thickness(5, 1, 5, 1),
                    Margin = new Thickness(7, 0, 0, 0),
                    VerticalAlignment = VerticalAlignment.Center,
                    Child = new TextBlock
                    {
                        Text = "已释放",
                        FontSize = 9.8,
                        FontWeight = FontWeights.SemiBold,
                        Foreground = BrCrimsonDark
                    }
                });
            }
            info.Children.Add(line1);

            string hoverBody = (!string.IsNullOrEmpty(cand.CautionBanner) ? cand.CautionBanner : (cand.SafetyPromise ?? ""))
                + "\n目录: " + cand.FullPath
                + (cand.IsLocked ? "" : string.Format("\n评分: SwiftScore {0}/100  ·  {1}", cand.Score.TotalScore, cand.ChannelBadge));
            BindClickDetailOnDescription(
                info,
                cand.Title ?? cand.ShortTitle,
                hoverBody,
                delegate
                {
                    _selectedCandidate = cand;
                    UpdateSelectedScoreText();
                });

            Grid.SetColumn(info, 2);
            g.Children.Add(info);

            // Col 3: 文件级透明抽屉按钮 + 打开目录核验按钮
            StackPanel actionPills = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
            if (!cand.IsLocked && cand.TopFiles != null && cand.TopFiles.Count > 0)
            {
                bool isExp = string.Equals(_expandedCandidateId, cand.Id, StringComparison.Ordinal);
                Border btnDrawer = new Border
                {
                    CornerRadius = new CornerRadius(5.5),
                    Background = isExp ? BrInkPrimary : BrSoftGrey,
                    Padding = new Thickness(7.5, 3.5, 7.5, 3.5),
                    Margin = new Thickness(0, 0, 5, 0),
                    Cursor = Cursors.Hand
                };
                btnDrawer.Child = new TextBlock
                {
                    Text = isExp ? "收起" : "明细",
                    FontSize = 10.4,
                    FontWeight = isExp ? FontWeights.SemiBold : FontWeights.Normal,
                    Foreground = isExp ? Brushes.White : BrInkPrimary
                };
                btnDrawer.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
                {
                    e.Handled = true;
                    _selectedCandidate = cand;
                    _expandedCandidateId = isExp ? "" : cand.Id;
                    UpdateSelectedScoreText();
                    RebuildWorkbenchList();
                };
                actionPills.Children.Add(btnDrawer);
            }

            Border btnOpenDir = new Border
            {
                CornerRadius = new CornerRadius(5.5),
                Background = BrSoftGrey,
                Padding = new Thickness(7.5, 3.5, 7.5, 3.5),
                Cursor = Cursors.Hand
            };
            btnOpenDir.Child = new TextBlock
            {
                Text = "目录",
                FontSize = 10.4,
                Foreground = BrInkSecondary
            };
            btnOpenDir.MouseEnter += delegate { btnOpenDir.Background = new SolidColorBrush(Color.FromRgb(0xE4, 0xE4, 0xE7)); };
            btnOpenDir.MouseLeave += delegate { btnOpenDir.Background = BrSoftGrey; };
            btnOpenDir.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                OpenFolderInExplorer(cand.FullPath);
            };
            actionPills.Children.Add(btnOpenDir);
            Grid.SetColumn(actionPills, 3);
            g.Children.Add(actionPills);

            // Col 4: 右对齐精致等宽感物理容量
            long dispBytes = cand.IsExecuted ? cand.EstimatedSaveBytes : cand.EffectiveSaveBytes;
            bool highlightSize = !cand.IsLocked && cand.IsChecked && dispBytes >= 200L * 1024L * 1024L;
            TextBlock sizeBig = new TextBlock
            {
                Text = (cand.IsLocked && cand.PhysicalClusterBytes == 0)
                    ? "核心铁锁"
                    : ByteFormatter.Format(dispBytes),
                FontSize = cand.IsLocked ? 11.4 : 12.6,
                FontWeight = FontWeights.SemiBold,
                Foreground = cand.IsLocked ? BrInkMuted : (highlightSize ? BrCrimsonDark : BrInkPrimary),
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(sizeBig, 4);
            g.Children.Add(sizeBig);

            row.Child = g;
            row.MouseEnter += delegate
            {
                if (_selectedCandidate == null || _selectedCandidate.Id != cand.Id)
                    row.Background = new SolidColorBrush(Color.FromRgb(0xFA, 0xFA, 0xFB));
                _kineticChamber.SetHoveredCandidate(cand.Id);
            };
            row.MouseLeave += delegate
            {
                row.Background = (_selectedCandidate != null && _selectedCandidate.Id == cand.Id) ? BrSoftGrey : Brushes.White;
                _kineticChamber.SetHoveredCandidate(null);
            };

            return row;
        }

        private UIElement BuildCheckCell(ScanCandidate cand)
        {
            if (cand.IsLocked)
            {
                return MakeStrokeIcon("M 5,9 H 15 V 16 H 5 Z M 7,9 V 6.5 A 3,3 0 0 1 13,6.5 V 9", Color.FromRgb(0xA1, 0xA1, 0xAA));
            }

            bool active = cand.IsChecked && !cand.IsExecuted;
            Border box = new Border
            {
                Width = 16,
                Height = 16,
                CornerRadius = new CornerRadius(4.5),
                Background = active ? BrCrimson : Brushes.White,
                BorderBrush = active ? BrCrimson : new SolidColorBrush(Color.FromRgb(0xC4, 0xC4, 0xCC)),
                BorderThickness = new Thickness(1.4),
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Center
            };
            if (active || cand.IsExecuted)
            {
                box.Child = new Path
                {
                    Data = Geometry.Parse("M 3.5,8.5 L 6.8,11.8 L 12.8,4.8"),
                    Stroke = cand.IsExecuted ? BrCrimson : Brushes.White,
                    StrokeThickness = 1.8,
                    StrokeStartLineCap = PenLineCap.Round,
                    StrokeEndLineCap = PenLineCap.Round,
                    Width = 11.5,
                    Height = 11.5,
                    Stretch = Stretch.Uniform
                };
            }

            box.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                if (!cand.IsLocked && !cand.IsExecuted)
                {
                    cand.IsChecked = !cand.IsChecked;
                    _selectedCandidate = cand;
                    UpdateDriveAndSummaryVisuals();
                    UpdateSelectedScoreText();
                    RebuildWorkbenchList();
                }
            };
            return box;
        }

        private Border BuildGradeBadge(ScanCandidate cand)
        {
            Brush bg;
            Brush fg;
            string text;
            if (cand.IsLocked || cand.Score.Grade == SwiftGrade.L)
            {
                bg = BrSoftGrey;
                fg = BrInkMuted;
                text = "L · 铁锁";
            }
            else if (cand.Score.Grade == SwiftGrade.S)
            {
                bg = BrCrimsonSoft;
                fg = BrCrimsonDark;
                text = "S · " + cand.Score.TotalScore;
            }
            else if (cand.Score.Grade == SwiftGrade.A)
            {
                bg = new SolidColorBrush(Color.FromRgb(0x20, 0x20, 0x24));
                fg = Brushes.White;
                text = "A · " + cand.Score.TotalScore;
            }
            else
            {
                bg = BrAmberSoft;
                fg = BrAmberText;
                text = "B · " + cand.Score.TotalScore;
            }

            Border b = new Border
            {
                CornerRadius = new CornerRadius(5.5),
                Background = bg,
                Padding = new Thickness(6.5, 2.5, 6.5, 2.5),
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Center
            };
            b.Child = new TextBlock
            {
                Text = text,
                FontSize = 10.2,
                FontWeight = FontWeights.SemiBold,
                Foreground = fg
            };
            return b;
        }

        private UIElement BuildCandidateFileDrawer(ScanCandidate cand)
        {
            Border drawer = new Border
            {
                CornerRadius = new CornerRadius(0, 0, 10, 10),
                Background = new SolidColorBrush(Color.FromRgb(0xF8, 0xF8, 0xFA)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(0xE2, 0xE2, 0xE8)),
                BorderThickness = new Thickness(1, 0, 1, 1),
                Margin = new Thickness(10, 0, 10, 8),
                Padding = new Thickness(12, 9, 12, 9)
            };

            StackPanel col = new StackPanel();
            Grid head = new Grid { Margin = new Thickness(0, 0, 0, 6) };
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            TextBlock prov = new TextBlock
            {
                Text = "开源白名单依据：" + cand.VerifiedSources + "  ·  取消勾选单文件即可在清理时跳过保留",
                FontSize = 10.6,
                Foreground = BrInkSecondary,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            Grid.SetColumn(prov, 0);
            head.Children.Add(prov);

            TextBlock countMeta = new TextBlock
            {
                Text = string.Format("Top {0} 最大文件样本 (共 {1} 个)", cand.TopFiles.Count, cand.FileCount),
                FontSize = 10.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = BrCrimsonDark
            };
            Grid.SetColumn(countMeta, 1);
            head.Children.Add(countMeta);
            col.Children.Add(head);

            int showMax = Math.Min(6, cand.TopFiles.Count);
            for (int i = 0; i < showMax; i++)
            {
                CandidateFileEntry fe = cand.TopFiles[i];
                bool included = !fe.IsExcluded && (cand.ExcludedFilePaths == null || !cand.ExcludedFilePaths.Contains(fe.FullPath));

                Border fRow = new Border
                {
                    CornerRadius = new CornerRadius(6),
                    Background = Brushes.White,
                    Padding = new Thickness(8, 5, 8, 5),
                    Margin = new Thickness(0, 2, 0, 2)
                };
                Grid fg = new Grid();
                fg.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(24) });
                fg.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                fg.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                fg.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(76) });

                Border miniChk = new Border
                {
                    Width = 15,
                    Height = 15,
                    CornerRadius = new CornerRadius(4),
                    Background = included ? BrInkPrimary : Brushes.White,
                    BorderBrush = included ? BrInkPrimary : new SolidColorBrush(Color.FromRgb(0xC4, 0xC4, 0xCC)),
                    BorderThickness = new Thickness(1.4),
                    Cursor = Cursors.Hand,
                    HorizontalAlignment = HorizontalAlignment.Left
                };
                if (included)
                {
                    miniChk.Child = new Path
                    {
                        Data = Geometry.Parse("M 3,7.5 L 6,10.5 L 11.5,4.2"),
                        Stroke = Brushes.White,
                        StrokeThickness = 1.7,
                        Width = 11,
                        Height = 11,
                        Stretch = Stretch.Uniform
                    };
                }
                miniChk.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
                {
                    e.Handled = true;
                    if (cand.IsExecuted) return;
                    if (fe.IsExcluded)
                    {
                        fe.IsExcluded = false;
                        cand.ExcludedFilePaths.Remove(fe.FullPath);
                    }
                    else
                    {
                        fe.IsExcluded = true;
                        cand.ExcludedFilePaths.Add(fe.FullPath);
                    }
                    UpdateDriveAndSummaryVisuals();
                    RebuildWorkbenchList();
                };
                Grid.SetColumn(miniChk, 0);
                fg.Children.Add(miniChk);

                StackPanel fMid = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                fMid.Children.Add(new TextBlock
                {
                    Text = fe.FileName,
                    FontSize = 11.2,
                    FontWeight = FontWeights.Medium,
                    Foreground = included ? BrInkPrimary : BrInkMuted,
                    MaxWidth = 280,
                    TextTrimming = TextTrimming.CharacterEllipsis
                });
                fMid.Children.Add(new TextBlock
                {
                    Text = fe.IsExcluded ? "  [已保留免删]" : string.Format("  · {0}天前", fe.AgeDays),
                    FontSize = 10.4,
                    Foreground = fe.IsExcluded ? BrAmberText : BrInkMuted,
                    VerticalAlignment = VerticalAlignment.Center
                });
                BindClickDetailOnDescription(fMid, fe.FileName, "完整路径: " + fe.FullPath, null);
                Grid.SetColumn(fMid, 1);
                fg.Children.Add(fMid);

                Border btnSelFile = new Border
                {
                    CornerRadius = new CornerRadius(5),
                    Background = BrSoftGrey,
                    Padding = new Thickness(6, 2, 6, 2),
                    Margin = new Thickness(6, 0, 8, 0),
                    Cursor = Cursors.Hand,
                    Child = new TextBlock { Text = "定位", FontSize = 10.2, Foreground = BrInkSecondary }
                };
                btnSelFile.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
                {
                    e.Handled = true;
                    OpenFolderInExplorer(fe.FullPath);
                };
                Grid.SetColumn(btnSelFile, 2);
                fg.Children.Add(btnSelFile);

                TextBlock szTb = new TextBlock
                {
                    Text = ByteFormatter.Format(fe.Bytes),
                    FontSize = 11.2,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = included ? BrInkPrimary : BrInkMuted,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    VerticalAlignment = VerticalAlignment.Center
                };
                Grid.SetColumn(szTb, 3);
                fg.Children.Add(szTb);

                fRow.Child = fg;
                col.Children.Add(fRow);
            }

            drawer.Child = col;
            return drawer;
        }

        private void BuildRadarDuplicateView()
        {
            int dirCount = (_currentReport.GiantDirectories != null) ? _currentReport.GiantDirectories.Count : 0;
            int fileCount = (_currentReport.RadarFiles != null) ? _currentReport.RadarFiles.Count : 0;
            int surgeCount = (_currentReport.SurgeItems != null) ? _currentReport.SurgeItems.Count : 0;

            if (_radarSubTab == 0)
                _txtWorkbenchHeader.Text = string.Format("全盘大目录极速透视 · Top {0} 吞盘大户", dirCount);
            else if (_radarSubTab == 1)
                _txtWorkbenchHeader.Text = string.Format("巨型单体与重复文件雷达 · {0} 项", fileCount);
            else
                _txtWorkbenchHeader.Text = string.Format("近 7 日空间增长追踪 · {0} 项", surgeCount);
            _txtSelectedScoreBreakdown.Text = "";

            long checkedRadarBytes = 0;
            int checkedRadarCount = 0;
            int movableTotalCount = 0;
            int movableDupCount = 0;
            for (int i = 0; i < _currentReport.RadarFiles.Count; i++)
            {
                RadarFileItem r = _currentReport.RadarFiles[i];
                if (r.CanMoveToVault && !r.IsMoved)
                {
                    movableTotalCount++;
                    if (r.IsDuplicateCopy) movableDupCount++;
                    if (r.IsCheckedForVault)
                    {
                        checkedRadarBytes += r.Bytes;
                        checkedRadarCount++;
                    }
                }
            }

            bool allMovableChecked = (movableTotalCount > 0 && checkedRadarCount >= movableTotalCount);

            // 顶部极简三段式透视导航条：[全盘大目录 | 巨型与查重 | 7日增长] + 右侧动态动作区
            Border bar = new Border
            {
                CornerRadius = new CornerRadius(10),
                Background = BrSoftGrey,
                Padding = new Thickness(8, 6, 10, 6),
                Margin = new Thickness(0, 2, 0, 8)
            };
            Grid bg = new Grid();
            bg.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            bg.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            bg.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            bg.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            bg.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            Border segBox = new Border
            {
                CornerRadius = new CornerRadius(8),
                Background = new SolidColorBrush(Color.FromRgb(0xE6, 0xE6, 0xEB)),
                Padding = new Thickness(2),
                Margin = new Thickness(0, 0, 10, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            StackPanel segRow = new StackPanel { Orientation = Orientation.Horizontal };

            Border tabDirs = CreateRadarSubTabPill(0, string.Format("全盘大目录 ({0})", dirCount),
                "全盘大文件夹透视（能不能删一眼看懂）",
                "极速扫描 C 盘最大的文件夹，直接用白话标明「放心去清理」「不可删 · 可搬D盘」与「系统与软件·勿删」");
            Border tabFiles = CreateRadarSubTabPill(1, string.Format("巨型与查重 ({0})", fileCount),
                "超大文件与重复安装包排查",
                "找出超大文件与完全重复的安装包；默认 0 勾选，勾选后先移到 D 盘后悔仓备份，随时能找回");
            Border tabSurge = CreateRadarSubTabPill(2, string.Format("7日增长 ({0})", surgeCount),
                "近 7 天是谁吃掉了 C 盘",
                "对比近 7 天新增写入体积，秒抓悄悄变大的软件缓存目录");

            segRow.Children.Add(tabDirs);
            segRow.Children.Add(tabFiles);
            segRow.Children.Add(tabSurge);
            segBox.Child = segRow;
            Grid.SetColumn(segBox, 0);
            bg.Children.Add(segBox);

            if (_radarSubTab == 0)
            {
                int unlistedCount = 0;
                for (int i = 0; i < dirCount; i++)
                {
                    if (_currentReport.GiantDirectories[i].IsUnlistedBlindSpot)
                        unlistedCount++;
                }
                TextBlock lensTag = new TextBlock
                {
                    Text = string.Format("发现 {0} 个可搬家/自查大文件夹 · 耗时 {1}ms", unlistedCount, _currentReport.GiantLensElapsedMs),
                    FontSize = 10.8,
                    Foreground = unlistedCount > 0 ? BrCrimsonDark : BrInkMuted,
                    FontWeight = unlistedCount > 0 ? FontWeights.Medium : FontWeights.Normal,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    VerticalAlignment = VerticalAlignment.Center
                };
                Grid.SetColumn(lensTag, 4);
                bg.Children.Add(lensTag);
                bar.Child = bg;
                _listHost.Children.Add(bar);

                BuildGiantDirectoryRows();
                return;
            }

            if (_radarSubTab == 2)
            {
                TextBlock engineTag = new TextBlock
                {
                    Text = string.Format("{0} · {1}ms", _currentReport.SurgeEngineLabel ?? "FindEx 内核流", _currentReport.SurgeScanElapsedMs),
                    FontSize = 10.8,
                    Foreground = BrInkMuted,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    VerticalAlignment = VerticalAlignment.Center
                };
                Grid.SetColumn(engineTag, 4);
                bg.Children.Add(engineTag);
                bar.Child = bg;
                _listHost.Children.Add(bar);

                BuildRadarSurgeRows();
                return;
            }

            TextBlock hint = new TextBlock
            {
                Text = checkedRadarCount > 0
                    ? string.Format("已选 {0}/{1} 项 · {2}", checkedRadarCount, movableTotalCount, ByteFormatter.Format(checkedRadarBytes))
                    : string.Format("可移 {0} 项", movableTotalCount),
                FontSize = 11.4,
                FontWeight = FontWeights.Medium,
                Foreground = BrInkPrimary,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            AttachDarkHoverTip(hint, "大文件与重复包规则", "最新主本、办公文档(.pdf/.docx/.xlsx)与设计稿已物理锁定免碰；下方带勾选框的安装包/归档均可安全迁入指定后悔仓。");
            Grid.SetColumn(hint, 1);
            bg.Children.Add(hint);

            if (movableDupCount > 0 && movableDupCount < movableTotalCount)
            {
                Border btnOnlyDup = new Border
                {
                    CornerRadius = new CornerRadius(7),
                    Background = Brushes.White,
                    Padding = new Thickness(9, 5, 9, 5),
                    Margin = new Thickness(6, 0, 4, 0),
                    Cursor = Cursors.Hand,
                    Child = new TextBlock { Text = "仅选重复", FontSize = 11, Foreground = BrInkSecondary }
                };
                AttachDarkHoverTip(btnOnlyDup, "仅勾选重复旧副本", "只勾选完全相同的重复安装包旧副本，不勾选独立大文件");
                btnOnlyDup.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
                {
                    e.Handled = true;
                    for (int i = 0; i < _currentReport.RadarFiles.Count; i++)
                    {
                        RadarFileItem r = _currentReport.RadarFiles[i];
                        if (r.CanMoveToVault && !r.IsMoved)
                            r.IsCheckedForVault = r.IsDuplicateCopy;
                    }
                    RebuildWorkbenchList();
                };
                Grid.SetColumn(btnOnlyDup, 2);
                bg.Children.Add(btnOnlyDup);
            }

            Border btnSelectAllMovable = new Border
            {
                CornerRadius = new CornerRadius(7),
                Background = Brushes.White,
                BorderBrush = new SolidColorBrush(Color.FromRgb(0xD4, 0xD4, 0xD8)),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(10, 5, 10, 5),
                Margin = new Thickness(6, 0, 6, 0),
                Cursor = movableTotalCount > 0 ? Cursors.Hand : Cursors.Arrow,
                Child = new TextBlock
                {
                    Text = allMovableChecked ? "取消全选" : "全选可移项",
                    FontSize = 11.2,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = BrInkPrimary
                }
            };
            AttachDarkHoverTip(btnSelectAllMovable, "一键全选 / 取消全选", "自动勾选或取消下方全部允许迁入后悔仓的可移动大文件与重复包（带锁保护项除外）");
            btnSelectAllMovable.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                if (movableTotalCount <= 0) return;
                bool targetCheck = !allMovableChecked;
                for (int i = 0; i < _currentReport.RadarFiles.Count; i++)
                {
                    RadarFileItem r = _currentReport.RadarFiles[i];
                    if (r.CanMoveToVault && !r.IsMoved)
                        r.IsCheckedForVault = targetCheck;
                }
                RebuildWorkbenchList();
            };
            Grid.SetColumn(btnSelectAllMovable, 3);
            bg.Children.Add(btnSelectAllMovable);

            string moveVaultText = checkedRadarCount > 0 ? ("移入后悔仓 · " + ByteFormatter.Format(checkedRadarBytes)) : "移入后悔仓";
            Border btnMoveVault;
            if (checkedRadarCount > 0)
            {
                ExecutionResult capturedVaultRes = null;
                btnMoveVault = CreateProgressActionButton(
                    moveVaultText,
                    BrCrimson,
                    BrCrimsonDark,
                    Brushes.White,
                    118,
                    delegate(Action<double, string> reportProg)
                    {
                        reportProg(0.18, "正在备份至后悔仓...");
                        capturedVaultRes = _engine.MoveSelectedRadarItemsToVault(_currentReport);
                        reportProg(0.95, "校验备份清单...");
                        return capturedVaultRes != null && capturedVaultRes.Success;
                    },
                    delegate(bool okVault)
                    {
                        if (capturedVaultRes != null && !string.IsNullOrEmpty(capturedVaultRes.VaultManifestPath))
                            _lastVaultManifestPath = capturedVaultRes.VaultManifestPath;
                        if (capturedVaultRes != null && capturedVaultRes.ReclaimedPhysicalBytes > 0)
                        {
                            _kineticChamber.TriggerDetonation(capturedVaultRes.ReclaimedPhysicalBytes);
                            TriggerFullScreenBurstFromChamber();
                        }
                        UpdateDriveAndSummaryVisuals();
                        RebuildWorkbenchList();
                    });
            }
            else
            {
                btnMoveVault = new Border
                {
                    CornerRadius = new CornerRadius(7),
                    Background = new SolidColorBrush(Color.FromRgb(0xD4, 0xD4, 0xD8)),
                    Padding = new Thickness(12, 5, 12, 5),
                    Cursor = Cursors.Arrow,
                    Child = new TextBlock
                    {
                        Text = "移入后悔仓",
                        FontSize = 11.2,
                        FontWeight = FontWeights.SemiBold,
                        Foreground = Brushes.White
                    }
                };
            }
            Grid.SetColumn(btnMoveVault, 4);
            bg.Children.Add(btnMoveVault);
            bar.Child = bg;
            _listHost.Children.Add(bar);

            for (int i = 0; i < _currentReport.RadarFiles.Count; i++)
            {
                RadarFileItem rf = _currentReport.RadarFiles[i];
                if (!string.IsNullOrEmpty(_searchKeyword))
                {
                    string kw = _searchKeyword.ToLowerInvariant();
                    if (rf.FullPath.ToLowerInvariant().IndexOf(kw) < 0 && rf.KindBadge.ToLowerInvariant().IndexOf(kw) < 0)
                        continue;
                }

                Border row = new Border
                {
                    CornerRadius = new CornerRadius(9),
                    Background = Brushes.White,
                    BorderBrush = BrDivider,
                    BorderThickness = new Thickness(0, 0, 0, 1),
                    Padding = new Thickness(8, 8, 10, 8),
                    Opacity = rf.IsMoved ? 0.5 : 1.0
                };

                Grid rg = new Grid();
                rg.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(28) });
                rg.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(132) });
                rg.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                rg.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                rg.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(84) });

                UIElement chkEl;
                if (!rf.CanMoveToVault)
                {
                    chkEl = MakeStrokeIcon("M 5,9 H 15 V 16 H 5 Z M 7,9 V 6.5 A 3,3 0 0 1 13,6.5 V 9", Color.FromRgb(0xA1, 0xA1, 0xAA));
                }
                else
                {
                    Border box = new Border
                    {
                        Width = 18,
                        Height = 18,
                        CornerRadius = new CornerRadius(5),
                        Background = rf.IsCheckedForVault ? BrCrimson : Brushes.White,
                        BorderBrush = rf.IsCheckedForVault ? BrCrimson : new SolidColorBrush(Color.FromRgb(0xC4, 0xC4, 0xCC)),
                        BorderThickness = new Thickness(1.5),
                        Cursor = Cursors.Hand,
                        HorizontalAlignment = HorizontalAlignment.Left,
                        VerticalAlignment = VerticalAlignment.Center
                    };
                    if (rf.IsCheckedForVault || rf.IsMoved)
                    {
                        box.Child = new Path
                        {
                            Data = Geometry.Parse("M 3.5,8.5 L 6.8,11.8 L 12.8,4.8"),
                            Stroke = rf.IsMoved ? BrCrimson : Brushes.White,
                            StrokeThickness = 2.0,
                            Width = 13,
                            Height = 13,
                            Stretch = Stretch.Uniform
                        };
                    }
                    box.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
                    {
                        e.Handled = true;
                        if (!rf.IsMoved)
                        {
                            rf.IsCheckedForVault = !rf.IsCheckedForVault;
                            RebuildWorkbenchList();
                        }
                    };
                    chkEl = box;
                }
                Grid.SetColumn(chkEl, 0);
                rg.Children.Add(chkEl);

                Brush badgeBg = rf.IsDuplicateCopy ? BrCrimsonSoft : (rf.IsSystemGiant ? BrInkPrimary : (rf.DuplicateGroupCount >= 2 ? BrInkPrimary : (rf.CanMoveToVault ? BrAmberSoft : BrSoftGrey)));
                Brush badgeFg = rf.IsDuplicateCopy ? BrCrimsonDark : (rf.IsSystemGiant ? Brushes.White : (rf.DuplicateGroupCount >= 2 ? Brushes.White : (rf.CanMoveToVault ? BrAmberText : BrInkMuted)));
                Border badge = new Border
                {
                    CornerRadius = new CornerRadius(6),
                    Background = badgeBg,
                    Padding = new Thickness(7, 3, 7, 3),
                    HorizontalAlignment = HorizontalAlignment.Left,
                    VerticalAlignment = VerticalAlignment.Center,
                    Child = new TextBlock { Text = rf.KindBadge, FontSize = 10.4, FontWeight = FontWeights.SemiBold, Foreground = badgeFg, TextTrimming = TextTrimming.CharacterEllipsis }
                };
                Grid.SetColumn(badge, 1);
                rg.Children.Add(badge);

                StackPanel mid = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(6, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center };
                mid.Children.Add(new TextBlock
                {
                    Text = rf.FileName,
                    FontSize = 12.1,
                    FontWeight = FontWeights.Medium,
                    Foreground = BrInkPrimary,
                    MaxWidth = 300,
                    TextTrimming = TextTrimming.CharacterEllipsis
                });
                mid.Children.Add(new TextBlock
                {
                    Text = rf.IsMoved ? "已入仓" : (rf.IsSystemGiant ? "内核巨兽" : string.Format("{0}天", rf.AgeDays)),
                    FontSize = 10.4,
                    Foreground = rf.IsMoved ? BrCrimson : (rf.IsSystemGiant ? BrCrimsonDark : BrInkMuted),
                    Margin = new Thickness(7, 1, 0, 0),
                    VerticalAlignment = VerticalAlignment.Center
                });
                BindClickDetailOnDescription(
                    mid,
                    rf.FileName,
                    (rf.IsMoved ? "已安全迁入指定后悔仓，随时可一键原路归位" : rf.SafetyAdvice) + "\n位置: " + rf.FullPath,
                    null);
                Grid.SetColumn(mid, 2);
                rg.Children.Add(mid);

                StackPanel actWrap = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                if (rf.IsSystemGiant)
                {
                    Border tuneBtn = new Border
                    {
                        CornerRadius = new CornerRadius(5.5),
                        Background = BrCrimsonSoft,
                        Padding = new Thickness(7.5, 3.5, 7.5, 3.5),
                        Margin = new Thickness(0, 0, 6, 0),
                        VerticalAlignment = VerticalAlignment.Center,
                        Cursor = Cursors.Hand,
                        Child = new TextBlock { Text = "去释放 →", FontSize = 10.2, FontWeight = FontWeights.SemiBold, Foreground = BrCrimsonDark }
                    };
                    AttachDarkHoverTip(tuneBtn, "前往安全释放空间", "这是 Windows 休眠或虚拟内存系统文件，不能直接粗暴删除；点击前往「存储扩展」页一键关闭休眠或搬到 D 盘即可安全腾出空间");
                    tuneBtn.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
                    {
                        e.Handled = true;
                        SwitchNavPage("LAB");
                    };
                    actWrap.Children.Add(tuneBtn);
                }

                Border locBtn = new Border
                {
                    CornerRadius = new CornerRadius(5.5),
                    Background = BrSoftGrey,
                    Padding = new Thickness(7.5, 3.5, 7.5, 3.5),
                    Margin = new Thickness(0, 0, 8, 0),
                    VerticalAlignment = VerticalAlignment.Center,
                    Cursor = Cursors.Hand,
                    Child = new TextBlock { Text = "定位", FontSize = 10.4, Foreground = BrInkSecondary }
                };
                locBtn.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
                {
                    e.Handled = true;
                    OpenFolderInExplorer(rf.FullPath);
                };
                actWrap.Children.Add(locBtn);
                Grid.SetColumn(actWrap, 3);
                rg.Children.Add(actWrap);

                TextBlock sz = new TextBlock
                {
                    Text = ByteFormatter.Format(rf.Bytes),
                    FontSize = 12.3,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = rf.IsSystemGiant ? BrCrimson : BrInkPrimary,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    VerticalAlignment = VerticalAlignment.Center
                };
                Grid.SetColumn(sz, 4);
                rg.Children.Add(sz);

                row.Child = rg;
                _listHost.Children.Add(row);
            }
        }

        private Border CreateRadarSubTabPill(int tabIndex, string label, string tipTitle, string tipBody)
        {
            bool active = (_radarSubTab == tabIndex);
            Border pill = new Border
            {
                CornerRadius = new CornerRadius(6),
                Background = active ? Brushes.White : Brushes.Transparent,
                Padding = new Thickness(9.5, 4, 9.5, 4),
                Cursor = Cursors.Hand,
                Child = new TextBlock
                {
                    Text = label,
                    FontSize = 11.0,
                    FontWeight = active ? FontWeights.SemiBold : FontWeights.Normal,
                    Foreground = active ? BrInkPrimary : BrInkSecondary
                }
            };
            AttachDarkHoverTip(pill, tipTitle, tipBody);
            pill.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                if (_radarSubTab != tabIndex)
                {
                    _radarSubTab = tabIndex;
                    RebuildWorkbenchList();
                }
            };
            return pill;
        }

        private void BuildGiantDirectoryRows()
        {
            if (_currentReport.GiantDirectories == null || _currentReport.GiantDirectories.Count == 0)
            {
                _listHost.Children.Add(new Border
                {
                    CornerRadius = new CornerRadius(10),
                    Background = BrSoftGrey,
                    Padding = new Thickness(14, 14, 14, 14),
                    Child = new TextBlock
                    {
                        Text = "当前扫描范围内未发现达到巨型阈值的大目录。",
                        FontSize = 11.8,
                        Foreground = BrInkSecondary
                    }
                });
                return;
            }

            long maxDirBytes = Math.Max(1L, _currentReport.GiantDirectories[0].TotalBytes);
            string targetDrive = (_currentScope == ExecutionScope.SandboxTargetRange)
                ? System.IO.Path.Combine(System.IO.Path.GetTempPath(), "SwiftClean_TargetAppsDrive\\")
                : (string.IsNullOrEmpty(_currentReport.VaultDriveName) ? "D:\\" : _currentReport.VaultDriveName);

            for (int i = 0; i < _currentReport.GiantDirectories.Count; i++)
            {
                GiantDirectoryItem gd = _currentReport.GiantDirectories[i];
                if (!string.IsNullOrEmpty(_searchKeyword))
                {
                    string kw = _searchKeyword.ToLowerInvariant();
                    if (gd.FullPath.ToLowerInvariant().IndexOf(kw) < 0 &&
                        (gd.GovernanceTag ?? "").ToLowerInvariant().IndexOf(kw) < 0 &&
                        (gd.LargestFileName ?? "").ToLowerInvariant().IndexOf(kw) < 0)
                        continue;
                }

                Border row = new Border
                {
                    CornerRadius = new CornerRadius(9),
                    Background = Brushes.White,
                    BorderBrush = BrDivider,
                    BorderThickness = new Thickness(0, 0, 0, 1),
                    Padding = new Thickness(9, 8, 10, 8)
                };

                Grid rg = new Grid();
                rg.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(34) });
                rg.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(108) });
                rg.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                rg.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                rg.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(86) });

                TextBlock rankTxt = new TextBlock
                {
                    Text = "#" + gd.Rank,
                    FontSize = 11.0,
                    FontWeight = gd.Rank <= 3 ? FontWeights.Bold : FontWeights.Medium,
                    Foreground = gd.Rank <= 3 ? BrCrimson : BrInkMuted,
                    VerticalAlignment = VerticalAlignment.Center
                };
                Grid.SetColumn(rankTxt, 0);
                rg.Children.Add(rankTxt);

                bool isSafeDirectClean = (gd.GovernanceTag == "放心去清理");
                Brush tagBg = gd.CanQuickRelocate ? BrCrimsonSoft : (gd.IsUnlistedBlindSpot ? BrAmberSoft : (isSafeDirectClean ? BrInkPrimary : BrSoftGrey));
                Brush tagFg = gd.CanQuickRelocate ? BrCrimsonDark : (gd.IsUnlistedBlindSpot ? BrAmberText : (isSafeDirectClean ? Brushes.White : BrInkMuted));
                Border tagBadge = new Border
                {
                    CornerRadius = new CornerRadius(5.5),
                    Background = tagBg,
                    Padding = new Thickness(6.5, 2.8, 6.5, 2.8),
                    HorizontalAlignment = HorizontalAlignment.Left,
                    VerticalAlignment = VerticalAlignment.Center,
                    Child = new TextBlock
                    {
                        Text = gd.GovernanceTag,
                        FontSize = 10.0,
                        FontWeight = FontWeights.SemiBold,
                        Foreground = tagFg,
                        TextTrimming = TextTrimming.CharacterEllipsis
                    }
                };
                Grid.SetColumn(tagBadge, 1);
                rg.Children.Add(tagBadge);

                StackPanel midCol = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 10, 0) };
                Grid titleRow = new Grid();
                titleRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                titleRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                TextBlock tbDirPath = new TextBlock
                {
                    Text = gd.DisplayPath,
                    FontSize = 11.8,
                    FontWeight = FontWeights.Medium,
                    Foreground = BrInkPrimary,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    VerticalAlignment = VerticalAlignment.Center
                };
                Grid.SetColumn(tbDirPath, 0);
                titleRow.Children.Add(tbDirPath);
                TextBlock tbFileCnt = new TextBlock
                {
                    Text = string.Format("{0} 文件", gd.FileCount),
                    FontSize = 10.2,
                    Foreground = BrInkMuted,
                    Margin = new Thickness(8, 1, 0, 0),
                    VerticalAlignment = VerticalAlignment.Center
                };
                Grid.SetColumn(tbFileCnt, 1);
                titleRow.Children.Add(tbFileCnt);
                midCol.Children.Add(titleRow);

                // 极简容量比例横条（对标 WizTree 视觉体积感，零花哨）
                double ratio = Math.Max(0.03, Math.Min(1.0, (double)gd.TotalBytes / (double)maxDirBytes));
                Border barTrack = new Border
                {
                    Height = 3.5,
                    CornerRadius = new CornerRadius(2),
                    Background = new SolidColorBrush(Color.FromRgb(0xF1, 0xF1, 0xF4)),
                    Margin = new Thickness(0, 4, 0, 0),
                    HorizontalAlignment = HorizontalAlignment.Stretch
                };
                Grid barFillGrid = new Grid();
                barFillGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(ratio, GridUnitType.Star) });
                barFillGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(0.001, 1.0 - ratio), GridUnitType.Star) });
                Border barFill = new Border
                {
                    CornerRadius = new CornerRadius(2),
                    Background = gd.CanQuickRelocate ? BrCrimson : (gd.IsUnlistedBlindSpot ? new SolidColorBrush(Color.FromRgb(0xD9, 0x77, 0x06)) : new SolidColorBrush(Color.FromRgb(0x52, 0x52, 0x5B)))
                };
                Grid.SetColumn(barFill, 0);
                barFillGrid.Children.Add(barFill);
                barTrack.Child = barFillGrid;
                midCol.Children.Add(barTrack);

                string maxFileInfo = !string.IsNullOrEmpty(gd.LargestFileName)
                    ? string.Format("\n目录内最大文件: {0} ({1})", gd.LargestFileName, ByteFormatter.Format(gd.LargestFileBytes))
                    : "";
                BindClickDetailOnDescription(
                    midCol,
                    gd.DirectoryName + " · " + ByteFormatter.Format(gd.TotalBytes),
                    "完整路径: " + gd.FullPath + maxFileInfo +
                    (gd.IsOrphanAppDataCandidate ? ("\n孤儿残留五道核验: " + gd.OrphanEvidenceSummary) : "") +
                    (gd.CanQuickRelocate ? "\n能不能删: 这里存着聊天记录、软件数据或 AI 模型，直接删会丢数据！点击右侧「搬到 D 盘 →」即可原样无损搬去其他盘腾空 C 盘" : ""),
                    null);
                Grid.SetColumn(midCol, 2);
                rg.Children.Add(midCol);

                StackPanel actRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                if (gd.IsOrphanAppDataCandidate)
                {
                    GiantDirectoryItem capturedOrphan = gd;
                    Border btnVaultOrphan = new Border
                    {
                        CornerRadius = new CornerRadius(5.5),
                        Background = BrAmberSoft,
                        Padding = new Thickness(7.5, 3.5, 7.5, 3.5),
                        Margin = new Thickness(0, 0, 6, 0),
                        Cursor = Cursors.Hand,
                        Child = new TextBlock { Text = "移入后悔仓", FontSize = 10.2, FontWeight = FontWeights.SemiBold, Foreground = BrAmberText }
                    };
                    AttachDarkHoverTip(btnVaultOrphan, "已卸载软件孤儿残留 · 安全隔离至跨盘后悔仓", gd.OrphanEvidenceSummary + "\n绝不直接硬删，迁入 D 盘后悔仓保留 14 天，随时可一键原路无损还原");
                    btnVaultOrphan.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
                    {
                        e.Handled = true;
                        if (_currentScope == ExecutionScope.RealDriveAuditOnly)
                        {
                            MessageBox.Show(this, "当前处于只读体检模式，请先切换为标准模式或演练靶场后再操作。", "只读保护提示", MessageBoxButton.OK, MessageBoxImage.Information);
                            return;
                        }
                        MessageBoxResult confirm = MessageBox.Show(
                            this,
                            "已通过五道证据核验判定该文件夹属于「已卸载软件遗留孤儿目录」：\n\n" +
                            "目录：" + capturedOrphan.FullPath + "\n" +
                            "核验：" + capturedOrphan.OrphanEvidenceSummary + "\n\n" +
                            "是否将其安全迁入跨盘后悔仓（不直接永久删除，14 天内随时可一键原路还原）？",
                            "移入跨盘后悔仓确认",
                            MessageBoxButton.OKCancel,
                            MessageBoxImage.Question);
                        if (confirm != MessageBoxResult.OK) return;

                        ExecutionResult exRes = _engine.EvacuateOrphanDirectoryToVault(_currentReport, capturedOrphan);
                        if (exRes.Success)
                        {
                            _currentReport.GiantDirectories.Remove(capturedOrphan);
                            if (exRes.ReclaimedPhysicalBytes > 0)
                                _kineticChamber.TriggerDetonation(exRes.ReclaimedPhysicalBytes);
                            UpdateDriveAndSummaryVisuals();
                            RebuildWorkbenchList();
                        }
                        else
                        {
                            MessageBox.Show(this, exRes.Message, "提示", MessageBoxButton.OK, MessageBoxImage.Information);
                        }
                    };
                    actRow.Children.Add(btnVaultOrphan);
                }
                else if (gd.CanQuickRelocate)
                {
                    GiantDirectoryItem capturedGd = gd;
                    Border btnReloc = new Border
                    {
                        CornerRadius = new CornerRadius(5.5),
                        Background = BrCrimsonSoft,
                        Padding = new Thickness(7.5, 3.5, 7.5, 3.5),
                        Margin = new Thickness(0, 0, 6, 0),
                        Cursor = Cursors.Hand,
                        Child = new TextBlock { Text = "搬到 D 盘 →", FontSize = 10.2, FontWeight = FontWeights.SemiBold, Foreground = BrCrimsonDark }
                    };
                    AttachDarkHoverTip(btnReloc, "不能直接删 · 一键无损搬到其他盘", "把整个大文件夹完整搬到 D 盘，原软件照常打开、聊天记录与 AI 模型一个不少，直接腾空 C 盘");
                    btnReloc.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
                    {
                        e.Handled = true;
                        StructuralAdviceItem customAdv;
                        string rejectWhy;
                        if (_engine.CreateCustomRelocationAdvice(_currentScope, _currentReport.ScopeRoot, capturedGd.FullPath, targetDrive, out customAdv, out rejectWhy))
                        {
                            bool exists = false;
                            for (int k = 0; k < _currentReport.StructuralAdvices.Count; k++)
                            {
                                if (string.Equals(_currentReport.StructuralAdvices[k].TargetPath, customAdv.TargetPath, StringComparison.OrdinalIgnoreCase))
                                {
                                    exists = true;
                                    break;
                                }
                            }
                            if (!exists)
                                _currentReport.StructuralAdvices.Insert(0, customAdv);
                            _labBannerStatus = "✓ 已加入搬家列表，点击右侧「搬到 D 盘」即可直接搬迁：" + customAdv.TargetPath;
                            UpdateDriveAndSummaryVisuals();
                            SwitchNavPage("LAB");
                        }
                        else
                        {
                            _labBannerStatus = "安全保护提示：" + rejectWhy;
                            SwitchNavPage("LAB");
                        }
                    };
                    actRow.Children.Add(btnReloc);
                }
                else if (gd.GovernanceTag == "放心去清理")
                {
                    Border btnClean = new Border
                    {
                        CornerRadius = new CornerRadius(5.5),
                        Background = BrSoftGrey,
                        Padding = new Thickness(7.5, 3.5, 7.5, 3.5),
                        Margin = new Thickness(0, 0, 6, 0),
                        Cursor = Cursors.Hand,
                        Child = new TextBlock { Text = "去清理 →", FontSize = 10.2, FontWeight = FontWeights.SemiBold, Foreground = BrInkPrimary }
                    };
                    btnClean.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
                    {
                        e.Handled = true;
                        SwitchNavPage("CLEAN");
                    };
                    actRow.Children.Add(btnClean);
                }

                GiantDirectoryItem locGd = gd;
                Border btnLoc = new Border
                {
                    CornerRadius = new CornerRadius(5.5),
                    Background = BrSoftGrey,
                    Padding = new Thickness(7.5, 3.5, 7.5, 3.5),
                    Margin = new Thickness(0, 0, 8, 0),
                    Cursor = Cursors.Hand,
                    Child = new TextBlock { Text = "定位", FontSize = 10.4, Foreground = BrInkSecondary }
                };
                btnLoc.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
                {
                    e.Handled = true;
                    OpenFolderInExplorer(locGd.FullPath);
                };
                actRow.Children.Add(btnLoc);
                Grid.SetColumn(actRow, 3);
                rg.Children.Add(actRow);

                TextBlock szTxt = new TextBlock
                {
                    Text = ByteFormatter.Format(gd.TotalBytes),
                    FontSize = 12.3,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = gd.IsUnlistedBlindSpot ? BrCrimson : BrInkPrimary,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    VerticalAlignment = VerticalAlignment.Center
                };
                Grid.SetColumn(szTxt, 4);
                rg.Children.Add(szTxt);

                row.Child = rg;
                _listHost.Children.Add(row);
            }
        }

        private void BuildRadarSurgeRows()
        {
            if (_currentReport.SurgeItems == null || _currentReport.SurgeItems.Count == 0)
            {
                _listHost.Children.Add(new Border
                {
                    CornerRadius = new CornerRadius(10),
                    Background = BrSoftGrey,
                    Padding = new Thickness(14, 14, 14, 14),
                    Child = new TextBlock
                    {
                        Text = "近 7 日未检测到明显暴涨的大目录。",
                        FontSize = 12.2,
                        Foreground = BrInkSecondary
                    }
                });
                return;
            }

            for (int i = 0; i < _currentReport.SurgeItems.Count; i++)
            {
                SpaceSurgeItem sg = _currentReport.SurgeItems[i];
                if (!string.IsNullOrEmpty(_searchKeyword))
                {
                    string kw = _searchKeyword.ToLowerInvariant();
                    if (sg.FullPath.ToLowerInvariant().IndexOf(kw) < 0 && sg.DirectoryName.ToLowerInvariant().IndexOf(kw) < 0)
                        continue;
                }

                bool isTop3 = (sg.Rank <= 3);
                Border row = new Border
                {
                    CornerRadius = new CornerRadius(9),
                    Background = Brushes.White,
                    BorderBrush = BrDivider,
                    BorderThickness = new Thickness(0, 0, 0, 1),
                    Padding = new Thickness(8, 9, 10, 9)
                };

                string culpritLine = !string.IsNullOrEmpty(sg.TopCulpritFile)
                    ? string.Format("最大热写文件: {0} ({1})\n", sg.TopCulpritFile, ByteFormatter.Format(sg.TopCulpritBytes))
                    : "";
                AttachDarkHoverTip(
                    row,
                    string.Format("暴涨 #{0} · 当前总占 {1}", sg.Rank, ByteFormatter.Format(sg.CurrentTotalBytes)),
                    string.Format("7日净增/热写: +{0} ({1})\n{2}目录路径: {3}",
                        ByteFormatter.Format(sg.DeltaBytes7d),
                        sg.BaselineTag,
                        culpritLine,
                        sg.FullPath));

                Grid rg = new Grid();
                rg.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(56) });
                rg.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(112) });
                rg.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                rg.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                rg.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(96) });

                Border rankTag = new Border
                {
                    CornerRadius = new CornerRadius(6),
                    Background = isTop3 ? BrCrimsonSoft : BrSoftGrey,
                    Padding = new Thickness(6, 3, 6, 3),
                    HorizontalAlignment = HorizontalAlignment.Left,
                    VerticalAlignment = VerticalAlignment.Center,
                    Child = new TextBlock
                    {
                        Text = isTop3 ? ("TOP " + sg.Rank) : ("#" + sg.Rank),
                        FontSize = 10.6,
                        FontWeight = FontWeights.Bold,
                        Foreground = isTop3 ? BrCrimsonDark : BrInkSecondary
                    }
                };
                Grid.SetColumn(rankTag, 0);
                rg.Children.Add(rankTag);

                Border baseTag = new Border
                {
                    CornerRadius = new CornerRadius(6),
                    Background = BrSoftGrey,
                    Padding = new Thickness(7, 3, 7, 3),
                    HorizontalAlignment = HorizontalAlignment.Left,
                    VerticalAlignment = VerticalAlignment.Center,
                    Child = new TextBlock
                    {
                        Text = sg.BaselineTag,
                        FontSize = 10.2,
                        Foreground = BrInkSecondary,
                        TextTrimming = TextTrimming.CharacterEllipsis
                    }
                };
                Grid.SetColumn(baseTag, 1);
                rg.Children.Add(baseTag);

                Grid mid = new Grid { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 8, 0) };
                mid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                mid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                TextBlock dirTb = new TextBlock
                {
                    Text = sg.DirectoryName,
                    FontSize = 12.1,
                    FontWeight = FontWeights.Medium,
                    Foreground = BrInkPrimary,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    VerticalAlignment = VerticalAlignment.Center
                };
                Grid.SetColumn(dirTb, 0);
                mid.Children.Add(dirTb);

                TextBlock totalTb = new TextBlock
                {
                    Text = string.Format("共 {0}", ByteFormatter.Format(sg.CurrentTotalBytes)),
                    FontSize = 10.4,
                    Foreground = BrInkMuted,
                    Margin = new Thickness(7, 0, 0, 0),
                    VerticalAlignment = VerticalAlignment.Center
                };
                Grid.SetColumn(totalTb, 1);
                mid.Children.Add(totalTb);

                BindClickDetailOnDescription(
                    mid,
                    string.Format("近 7 日增长 #{0} · 当前总占 {1}", sg.Rank, ByteFormatter.Format(sg.CurrentTotalBytes)),
                    string.Format("7日净增/热写: +{0} ({1})\n{2}目录路径: {3}",
                        ByteFormatter.Format(sg.DeltaBytes7d),
                        sg.BaselineTag,
                        culpritLine,
                        sg.FullPath),
                    null);
                Grid.SetColumn(mid, 2);
                rg.Children.Add(mid);

                Border btnLoc = new Border
                {
                    CornerRadius = new CornerRadius(5.5),
                    Background = BrSoftGrey,
                    Padding = new Thickness(7.5, 3.5, 7.5, 3.5),
                    Margin = new Thickness(0, 0, 8, 0),
                    VerticalAlignment = VerticalAlignment.Center,
                    Cursor = Cursors.Hand,
                    Child = new TextBlock { Text = "定位", FontSize = 10.4, Foreground = BrInkSecondary }
                };
                string targetDir = sg.FullPath;
                btnLoc.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
                {
                    e.Handled = true;
                    OpenFolderInExplorer(targetDir);
                };
                Grid.SetColumn(btnLoc, 3);
                rg.Children.Add(btnLoc);

                TextBlock deltaTb = new TextBlock
                {
                    Text = "+" + ByteFormatter.Format(sg.DeltaBytes7d),
                    FontSize = 12.4,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = isTop3 ? BrCrimsonDark : BrInkPrimary,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    VerticalAlignment = VerticalAlignment.Center
                };
                Grid.SetColumn(deltaTb, 4);
                rg.Children.Add(deltaTb);

                row.Child = rg;
                _listHost.Children.Add(row);
            }
        }

        private UIElement BuildDiskTopologyCard(SystemDiskTopology topo)
        {
            Border wrap = new Border
            {
                CornerRadius = new CornerRadius(10),
                Background = new SolidColorBrush(Color.FromRgb(0xFA, 0xFA, 0xFC)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(0xE4, 0xE4, 0xEA)),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(11, 8, 11, 8),
                Margin = new Thickness(0, 2, 0, 7)
            };

            StackPanel root = new StackPanel();
            Grid head = new Grid { Margin = new Thickness(0, 0, 0, 6) };
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            StackPanel leftInfo = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            Border badge = new Border
            {
                CornerRadius = new CornerRadius(4.5),
                Background = topo.CanExtendCOnline ? BrCrimson : BrInkPrimary,
                Padding = new Thickness(6.5, 2, 6.5, 2),
                Margin = new Thickness(0, 0, 7, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock
                {
                    Text = topo.CanExtendCOnline ? "可在线扩充卷" : "GPT 分区拓扑",
                    FontSize = 10.0,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = Brushes.White
                }
            };
            leftInfo.Children.Add(badge);

            string modelStr = string.IsNullOrEmpty(topo.DiskModel) ? ("物理盘 #" + topo.DiskNumber) : topo.DiskModel;
            leftInfo.Children.Add(new TextBlock
            {
                Text = modelStr + " · 总计 " + ByteFormatter.Format(topo.DiskTotalBytes),
                FontSize = 11.2,
                FontWeight = FontWeights.Medium,
                Foreground = BrInkPrimary,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            });
            Grid.SetColumn(leftInfo, 0);
            head.Children.Add(leftInfo);

            StackPanel rightActions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

            Border btnGuide = new Border
            {
                CornerRadius = new CornerRadius(5),
                Background = BrCrimsonSoft,
                Padding = new Thickness(8, 3, 8, 3),
                Margin = new Thickness(0, 0, 6, 0),
                Cursor = Cursors.Hand,
                VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock { Text = "物理扩卷说明", FontSize = 10.2, FontWeight = FontWeights.SemiBold, Foreground = BrCrimsonDark }
            };
            AttachDarkHoverTip(btnGuide, "如何将 D 盘空间划拨给 C 盘（如 +20 GB）？", "点击查看本机 GPT 物理扇区 (LBA) 边界诊断与 100% 零开机风险的微软原生扩卷方案");
            btnGuide.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                ShowVolumeExtendGuideDialog(topo);
            };
            rightActions.Children.Add(btnGuide);

            Border btnDiskMgmt = new Border
            {
                CornerRadius = new CornerRadius(5),
                Background = BrSoftGrey,
                Padding = new Thickness(8, 3, 8, 3),
                Cursor = Cursors.Hand,
                VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock { Text = "系统磁盘管理", FontSize = 10.2, Foreground = BrInkSecondary }
            };
            AttachDarkHoverTip(
                btnDiskMgmt,
                "打开 Windows 原生磁盘管理 (diskmgmt.msc)",
                "关于 C 盘物理分区卷扩展 (Volume Extend) 的安全边界：\n" +
                "1. 仅当 C: 右侧存在「紧邻未分配扇区」时，Windows 内核才允许在线零风险扩充 C 盘物理容量。\n" +
                "2. 若 C: 紧邻 D: 首扇区，强行移动 D: 起始扇区需离线重写全卷 $MFT 元数据，断电即导致引导损坏（开源 GParted 亦仅限 Linux LiveUSB 离线操作）。\n" +
                "3. 下方集成三大跨卷存储迁移引擎（系统库重定向 + WSL2 虚拟卷迁移 + NTFS 目录联接），免重启、零引导风险。");
            btnDiskMgmt.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                try { Process.Start(new ProcessStartInfo("diskmgmt.msc") { UseShellExecute = true }); } catch { }
            };
            rightActions.Children.Add(btnDiskMgmt);

            Grid.SetColumn(rightActions, 1);
            head.Children.Add(rightActions);
            root.Children.Add(head);

            // 比例分区色带
            Grid barGrid = new Grid { Height = 22, Margin = new Thickness(0, 0, 0, 5) };
            int sliceCount = topo.Slices != null ? topo.Slices.Count : 0;
            for (int i = 0; i < sliceCount; i++)
            {
                DiskPartitionSlice sl = topo.Slices[i];
                // 视觉最小权重保底，防止 512MB EFI 缩成看不见的 1px 细线
                double ratio = topo.DiskTotalBytes > 0 ? ((double)sl.SizeBytes / (double)topo.DiskTotalBytes) : (1.0 / Math.Max(1, sliceCount));
                double visualStar = Math.Max(0.085, ratio);
                barGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(visualStar, GridUnitType.Star) });

                Brush segBg;
                Brush segFg = Brushes.White;
                if (sl.IsCDrive)
                {
                    segBg = BrCrimson;
                }
                else if (sl.IsUnallocated)
                {
                    segBg = sl.IsRightAdjacentToC
                        ? new SolidColorBrush(Color.FromRgb(0x16, 0xA3, 0x4A))
                        : new SolidColorBrush(Color.FromRgb(0xE4, 0xE4, 0xE7));
                    if (!sl.IsRightAdjacentToC) segFg = BrInkSecondary;
                }
                else if (!string.IsNullOrEmpty(sl.DriveLetter))
                {
                    segBg = new SolidColorBrush(Color.FromRgb(0x27, 0x27, 0x2F));
                }
                else
                {
                    segBg = new SolidColorBrush(Color.FromRgb(0x71, 0x71, 0x7A));
                }

                Border seg = new Border
                {
                    CornerRadius = new CornerRadius(i == 0 ? 5 : 2, i == sliceCount - 1 ? 5 : 2, i == sliceCount - 1 ? 5 : 2, i == 0 ? 5 : 2),
                    Background = segBg,
                    Margin = new Thickness(i == 0 ? 0 : 2, 0, 0, 0),
                    Padding = new Thickness(5, 0, 5, 0),
                    Child = new TextBlock
                    {
                        Text = sl.Label,
                        FontSize = 9.8,
                        FontWeight = FontWeights.Medium,
                        Foreground = segFg,
                        VerticalAlignment = VerticalAlignment.Center,
                        HorizontalAlignment = HorizontalAlignment.Center,
                        TextTrimming = TextTrimming.CharacterEllipsis
                    }
                };
                string segTip = string.Format(
                    "{0} ({1})\n起始偏移: {2}\n分区容量: {3}{4}",
                    sl.Label,
                    sl.RoleTag,
                    ByteFormatter.Format(sl.OffsetBytes),
                    ByteFormatter.Format(sl.SizeBytes),
                    sl.FreeBytes > 0 ? ("\n当前空闲: " + ByteFormatter.Format(sl.FreeBytes)) : "");
                BindClickDetailOnDescription(seg, "物理分区切片详情", segTip, null);
                Grid.SetColumn(seg, i);
                barGrid.Children.Add(seg);
            }
            root.Children.Add(barGrid);

            root.Children.Add(new TextBlock
            {
                Text = topo.RightNeighborSummary,
                FontSize = 10.4,
                Foreground = topo.CanExtendCOnline ? BrCrimsonDark : BrInkSecondary,
                TextTrimming = TextTrimming.CharacterEllipsis
            });

            wrap.Child = root;
            return wrap;
        }

        /// <summary>
        /// v7.2 物理分区卷容量扩展（如 D 盘划拨 20 GB 给 C 盘）底层 LBA 诊断与微软零开机风险操作向导
        /// </summary>
        private void ShowVolumeExtendGuideDialog(SystemDiskTopology topo)
        {
            Window dlg = new Window
            {
                Title = "GPT 分区卷容量扩展诊断与安全说明",
                Owner = this,
                Width = 540,
                SizeToContent = SizeToContent.Height,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                ResizeMode = ResizeMode.NoResize,
                WindowStyle = WindowStyle.None,
                AllowsTransparency = true,
                Background = Brushes.Transparent,
                FontFamily = this.FontFamily
            };

            Border card = new Border
            {
                Margin = new Thickness(16),
                CornerRadius = new CornerRadius(14),
                Background = Brushes.White,
                BorderBrush = BrDivider,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(20, 18, 20, 18),
                Effect = new DropShadowEffect { BlurRadius = 24, ShadowDepth = 6, Opacity = 0.20, Color = Colors.Black }
            };

            StackPanel body = new StackPanel();
            body.Children.Add(new TextBlock
            {
                Text = "为什么不能直接在线「从 D 盘切 20 GB 并入 C 盘」？",
                FontSize = 14.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = BrInkPrimary,
                Margin = new Thickness(0, 0, 0, 10)
            });

            string cSizeStr = (topo != null && topo.CDriveSizeBytes > 0) ? ByteFormatter.Format(topo.CDriveSizeBytes) : "150.00 GB";
            body.Children.Add(new TextBlock
            {
                Text = string.Format(
                    "1. 物理扇区连续性铁律（GPT / NTFS 卷扩展原理）：\n" +
                    "   当前本机 C: 盘总容量为 {0}，其末尾物理扇区与相邻分区首扇区紧邻（0 字节间隙）。若在系统内直接「压缩 D 盘 20 GB」，产生的未分配空间位于 D 盘尾部而非 C 盘右侧，Windows 内核无法跨越 D 盘首扇区扩充 C 盘。\n\n" +
                    "2. 开源与第三方「左移分区首扇区」的真实开机风险：\n" +
                    "   要把 D 盘腾出的空间挪到 C 盘右侧，必须将 D 盘数百 GB 数据的起始簇与 $MFT 主文件表整体右移。目前 Windows 下无成熟开源在线移簇引擎；Linux 开源 GParted（libparted + ntfsresize）亦强制要求制作 LiveUSB 离线启动，一旦移簇中途断电或异常将导致文件系统或引导损坏（违背本产品 100% 零开机风险红线）。\n\n" +
                    "3. 100% 微软官方支持的两种绝对安全路径：\n" +
                    "   • 路径 A（免格盘 · 即刻生效）：使用本页下方的「系统库跨卷重定向 / WSL2 虚拟卷迁移 / NTFS 目录联接」，把 C 盘大目录无缝挂载到 D 盘，免重启直接释放数十 GB 可用空间。\n" +
                    "   • 路径 B（真正把 C 盘上限从 {0} 扩至 +20 GB 甚至更大）：将 D 盘已用数据临时备份至移动硬盘 → 在「系统磁盘管理」删除 D 卷（此时全盘空闲区紧邻 C: 右侧） → 点击敏清「在线扩充卷」或系统「扩展卷」按需增加 +20 GB → 剩余空间新建回 D 盘并拷回数据。全程 100% 微软原生内核操作，零移簇、零蓝屏风险。",
                    cSizeStr),
                FontSize = 11.4,
                Foreground = BrInkSecondary,
                TextWrapping = TextWrapping.Wrap,
                LineHeight = 18.2
            });

            StackPanel footer = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 14, 0, 0)
            };

            Border btnOpenMgmt = new Border
            {
                CornerRadius = new CornerRadius(6),
                Background = BrSoftGrey,
                Padding = new Thickness(12, 6, 12, 6),
                Margin = new Thickness(0, 0, 8, 0),
                Cursor = Cursors.Hand,
                Child = new TextBlock { Text = "打开系统磁盘管理", FontSize = 11.2, Foreground = BrInkPrimary }
            };
            btnOpenMgmt.MouseLeftButtonDown += delegate
            {
                try { Process.Start(new ProcessStartInfo("diskmgmt.msc") { UseShellExecute = true }); } catch { }
                dlg.Close();
            };
            footer.Children.Add(btnOpenMgmt);

            Border btnClose = new Border
            {
                CornerRadius = new CornerRadius(6),
                Background = BrCrimson,
                Padding = new Thickness(16, 6, 16, 6),
                Cursor = Cursors.Hand,
                Child = new TextBlock { Text = "我知道了", FontSize = 11.2, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White }
            };
            btnClose.MouseLeftButtonDown += delegate { dlg.Close(); };
            footer.Children.Add(btnClose);

            body.Children.Add(footer);
            card.Child = body;
            dlg.Content = card;
            dlg.ShowDialog();
        }

        private void BuildStructuralLabView()
        {
            _txtWorkbenchHeader.Text = string.Format("分区卷扩展与跨卷存储迁移 · {0} 项", _currentReport.StructuralAdvices.Count);
            _txtSelectedScoreBreakdown.Text = !string.IsNullOrEmpty(_labBannerStatus) ? _labBannerStatus : "";

            bool isSandbox = (_currentScope == ExecutionScope.SandboxTargetRange);
            string targetDrive = isSandbox
                ? System.IO.Path.Combine(System.IO.Path.GetTempPath(), "SwiftClean_TargetAppsDrive\\")
                : (string.IsNullOrEmpty(_currentReport.VaultDriveName) ? "D:\\" : _currentReport.VaultDriveName);
            string targetAppsRoot = isSandbox ? targetDrive : System.IO.Path.Combine(targetDrive, "SwiftClean_Apps");
            string volWhy;
            bool volOk = Win32Native.ValidateRelocationTargetVolume(targetDrive, isSandbox, out volWhy);

            // v7.0: 顶部物理硬盘分区邻接拓扑透视卡
            if (_currentReport.DiskTopology != null && _currentReport.DiskTopology.IsAvailable)
            {
                _listHost.Children.Add(BuildDiskTopologyCard(_currentReport.DiskTopology));
            }

            // P1-4 & v7.0: 跨盘无痛扩容控制与自选大目录栏
            Border labBar = new Border
            {
                CornerRadius = new CornerRadius(9),
                Background = BrSoftGrey,
                Padding = new Thickness(11, 7, 11, 7),
                Margin = new Thickness(0, 0, 0, 7)
            };
            Grid lg = new Grid();
            lg.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            lg.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            lg.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            StackPanel barLeft = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            Border gatePill = new Border
            {
                CornerRadius = new CornerRadius(4.5),
                Background = volOk ? BrInkPrimary : BrAmberSoft,
                Padding = new Thickness(6.5, 2, 6.5, 2),
                Margin = new Thickness(0, 0, 7, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock
                {
                    Text = volOk ? "不丢数据 · 安全释放" : "目标盘不可用",
                    FontSize = 10.0,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = volOk ? Brushes.White : BrAmberText
                }
            };
            barLeft.Children.Add(gatePill);
            barLeft.Children.Add(new TextBlock
            {
                Text = volOk
                    ? ("不能删的软件/模型一键搬去 " + targetDrive.TrimEnd('\\') + " 盘 · 旧补丁/旧驱动/休眠空间零黑框直清")
                    : volWhy,
                FontSize = 10.8,
                FontWeight = FontWeights.Normal,
                Foreground = BrInkSecondary,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            });
            AttachDarkHoverTip(
                barLeft,
                "能不能删 · 怎么释放（全程不弹黑框，不影响开机）",
                "1. 不能硬删的大目录：聊天缓存、AI 模型库、下载/视频文件夹一键完整搬到其他盘，软件照常打开\n" +
                "2. 可以直接清的旧备份：系统更新旧补丁、淘汰旧版显卡驱动一键清理释放\n" +
                "3. 系统大文件无损瘦身：不用休眠可一键关闭释放十几 GB，虚拟硬盘可无损瘦身");
            Grid.SetColumn(barLeft, 0);
            lg.Children.Add(barLeft);

            Border btnPickCustom = new Border
            {
                CornerRadius = new CornerRadius(5.5),
                Background = BrCrimson,
                Padding = new Thickness(9, 4, 9, 4),
                Margin = new Thickness(8, 0, 5, 0),
                Cursor = Cursors.Hand,
                VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock { Text = "+ 自选大文件夹搬家", FontSize = 10.4, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White }
            };
            AttachDarkHoverTip(btnPickCustom, "把任意不能删的大文件夹搬到其他盘", "选择占空间的软件数据、游戏或 AI 模型文件夹，自动检查安全后完整搬去 D 盘，原软件无感知照常用");
            btnPickCustom.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                IntPtr hwnd = new WindowInteropHelper(this).Handle;
                string picked = Win32Native.PickFolderDialog(hwnd, "请选择 C: 盘需执行跨卷联接迁移的独立目录（自动拦截系统/UWP禁区）");
                if (!string.IsNullOrEmpty(picked))
                {
                    StructuralAdviceItem customAdv;
                    string rejectWhy;
                    if (_engine.CreateCustomRelocationAdvice(_currentScope, _currentReport.ScopeRoot, picked, targetDrive, out customAdv, out rejectWhy))
                    {
                        bool existsAlready = false;
                        for (int k = 0; k < _currentReport.StructuralAdvices.Count; k++)
                        {
                            if (string.Equals(_currentReport.StructuralAdvices[k].TargetPath, customAdv.TargetPath, StringComparison.OrdinalIgnoreCase))
                            {
                                existsAlready = true;
                                break;
                            }
                        }
                        if (!existsAlready)
                            _currentReport.StructuralAdvices.Insert(0, customAdv);
                        _labBannerStatus = "✓ 已通过安全门禁审查并加入搬家列表：" + customAdv.TargetPath;
                        UpdateDriveAndSummaryVisuals();
                        RebuildWorkbenchList();
                    }
                    else
                    {
                        _labBannerStatus = "安全门禁已拦截：" + rejectWhy;
                        RebuildWorkbenchList();
                    }
                }
            };
            Grid.SetColumn(btnPickCustom, 1);
            lg.Children.Add(btnPickCustom);

            Border btnOpenAppsRoot = new Border
            {
                CornerRadius = new CornerRadius(5.5),
                Background = Brushes.White,
                Padding = new Thickness(8, 4, 8, 4),
                Cursor = Cursors.Hand,
                VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock { Text = "目标仓", FontSize = 10.4, Foreground = BrInkSecondary }
            };
            AttachDarkHoverTip(btnOpenAppsRoot, "打开跨卷迁移目标承载目录", targetAppsRoot);
            btnOpenAppsRoot.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                try { Directory.CreateDirectory(targetAppsRoot); } catch { }
                OpenFolderInExplorer(targetAppsRoot);
            };
            Grid.SetColumn(btnOpenAppsRoot, 2);
            lg.Children.Add(btnOpenAppsRoot);

            labBar.Child = lg;
            _listHost.Children.Add(labBar);

            if (_currentReport.StructuralAdvices.Count == 0)
            {
                _listHost.Children.Add(new TextBlock
                {
                    Text = "当前未发现待迁移的大目录，也可点击右上角「+ 自选目录搬家」指定任意独立大文件夹。",
                    FontSize = 12.5,
                    Foreground = BrInkSecondary,
                    Margin = new Thickness(8, 20, 8, 20)
                });
                return;
            }

            _demoLabProgressOuter = null;
            _demoLabProgressFill = null;
            _demoLabProgressText = null;
            _demoLabFirstDescTarget = null;
            _demoLabFirstDescTitle = null;
            _demoLabFirstDescBody = null;

            for (int i = 0; i < _currentReport.StructuralAdvices.Count; i++)
            {
                StructuralAdviceItem item = _currentReport.StructuralAdvices[i];
                Border card = new Border
                {
                    CornerRadius = new CornerRadius(9),
                    Background = BrSoftGrey,
                    Padding = new Thickness(11, 8.5, 11, 8.5),
                    Margin = new Thickness(0, 1.5, 0, 5.5)
                };

                string tipDetail = item.Subtitle
                    + "\n安全说明: " + item.RiskNote
                    + "\n源路径: " + item.TargetPath
                    + (!string.IsNullOrEmpty(item.DestinationPath) ? ("\n迁往目标: " + item.DestinationPath) : "");

                Grid g = new Grid();
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                Grid head = new Grid { VerticalAlignment = VerticalAlignment.Center };
                head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                Border tag = new Border
                {
                    CornerRadius = new CornerRadius(4.5),
                    Background = (item.IsAlreadyJunction || item.IsAlreadyRedirected || item.IsOnlinePartitionExtendRule) ? BrCrimson : BrInkPrimary,
                    Padding = new Thickness(6.5, 2, 6.5, 2),
                    Margin = new Thickness(0, 0, 7, 0),
                    VerticalAlignment = VerticalAlignment.Center
                };
                tag.Child = new TextBlock { Text = item.Kind, FontSize = 9.8, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White };
                Grid.SetColumn(tag, 0);
                head.Children.Add(tag);

                if (!item.IsHibernationRule && !string.IsNullOrEmpty(item.BlockingProcessSummary))
                {
                    string shortState;
                    if (item.IsDriverCleanupRule || item.IsWinSxSCleanupRule || item.IsWindowsOldRule || item.IsOnlinePartitionExtendRule || item.IsWslDistroRelocationRule)
                    {
                        shortState = item.BlockingProcessSummary;
                    }
                    else if (item.IsPagefileTuningRule)
                    {
                        shortState = item.IsPagefileAlreadyOffC ? "已跨盘托管" : "系统分页";
                    }
                    else if (item.IsKnownFolderRedirectRule)
                    {
                        shortState = item.IsProcessRunning ? "占用中" : (item.IsAlreadyRedirected ? "已外置" : "官方API");
                    }
                    else if (item.IsSqliteVacuumRule)
                    {
                        shortState = "零删记录";
                    }
                    else
                    {
                        shortState = item.IsProcessRunning
                            ? CleanEngine.GetShortBusyPillText(item)
                            : (item.IsAlreadyJunction ? "已建软链" : "可立即搬");
                    }
                    Border procPill = new Border
                    {
                        CornerRadius = new CornerRadius(4.5),
                        Background = item.IsProcessRunning ? BrAmberSoft : Brushes.White,
                        Padding = new Thickness(6, 2, 6, 2),
                        Margin = new Thickness(0, 0, 7, 0),
                        VerticalAlignment = VerticalAlignment.Center,
                        Child = new TextBlock
                        {
                            Text = shortState,
                            FontSize = 9.8,
                            FontWeight = FontWeights.Normal,
                            Foreground = item.IsProcessRunning ? BrAmberText : BrInkSecondary
                        }
                    };
                    Grid.SetColumn(procPill, 1);
                    head.Children.Add(procPill);
                }

                TextBlock tbItemTitle = new TextBlock
                {
                    Text = item.Title,
                    FontSize = 12.1,
                    FontWeight = FontWeights.Medium,
                    Foreground = BrInkPrimary,
                    VerticalAlignment = VerticalAlignment.Center,
                    TextTrimming = TextTrimming.CharacterEllipsis
                };
                Grid.SetColumn(tbItemTitle, 2);
                head.Children.Add(tbItemTitle);
                BindClickDetailOnDescription(head, item.Title, tipDetail, null);
                if (_demoLabFirstDescTarget == null)
                {
                    _demoLabFirstDescTarget = head;
                    _demoLabFirstDescTitle = item.Title;
                    _demoLabFirstDescBody = tipDetail;
                }
                Grid.SetColumn(head, 0);
                g.Children.Add(head);

                bool isAlreadyOptimal = item.IsAlreadyJunction || item.IsAlreadyRedirected ||
                    (item.IsHibernationRule && string.Equals(item.HibernationState, "Off", StringComparison.OrdinalIgnoreCase)) ||
                    (item.IsPagefileTuningRule && item.IsPagefileAlreadyOffC);

                StackPanel right = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0) };
                right.Children.Add(new TextBlock
                {
                    Text = item.BadgeText,
                    FontSize = 12.3,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = isAlreadyOptimal ? BrInkSecondary : BrCrimson,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(0, 0, 10, 0)
                });

                // v7.7 辅助次级按钮：休眠「留快速启动 / 恢复完整」与虚拟内存「系统设置」
                if (item.IsHibernationRule && !string.Equals(item.HibernationState, "Off", StringComparison.OrdinalIgnoreCase))
                {
                    bool isFullHib = string.Equals(item.HibernationState, "Full", StringComparison.OrdinalIgnoreCase);
                    StructuralAdviceItem capturedHibSub = item;
                    ExecutionScope capturedHibScope = _currentScope;
                    string capturedHibRoot = _currentReport.ScopeRoot;
                    long subSavedBytes = 0;
                    string subHibMsg = "";

                    Border subHibBtn = CreateProgressActionButton(
                        isFullHib ? "减半留快启" : "恢复完整",
                        Brushes.White,
                        BrCrimsonSoft,
                        BrInkPrimary,
                        72,
                        delegate(Action<double, string> reportProg)
                        {
                            return _engine.ExecuteHibernationModeViaUac(
                                capturedHibScope,
                                capturedHibRoot,
                                isFullHib ? "reduced" : "on",
                                reportProg,
                                out subSavedBytes,
                                out subHibMsg);
                        },
                        delegate(bool okH)
                        {
                            _labBannerStatus = subHibMsg;
                            if (okH && subSavedBytes > 0) _kineticChamber.TriggerDetonation(subSavedBytes);
                            if (okH) TriggerScanAsync(capturedHibScope, false);
                            else RebuildWorkbenchList();
                        });
                    subHibBtn.BorderBrush = new SolidColorBrush(Color.FromRgb(0xD4, 0xD4, 0xD8));
                    subHibBtn.BorderThickness = new Thickness(1);
                    subHibBtn.Margin = new Thickness(0, 0, 6, 0);
                    AttachDarkHoverTip(
                        subHibBtn,
                        isFullHib ? "减半释放一半空间（保留开机快速启动）" : "恢复完整深度休眠模式",
                        isFullHib ? "无需重启也不弹黑框，保留 Windows 快速启动的同时立即腾出一半休眠空间" : "恢复支持笔记本合盖深度休眠的完整模式");
                    right.Children.Add(subHibBtn);
                }
                else if (item.IsPagefileTuningRule)
                {
                    Border sysPfBtn = new Border
                    {
                        CornerRadius = new CornerRadius(5.5),
                        Background = Brushes.White,
                        BorderBrush = new SolidColorBrush(Color.FromRgb(0xD4, 0xD4, 0xD8)),
                        BorderThickness = new Thickness(1),
                        Padding = new Thickness(8, 3.5, 8, 3.5),
                        Margin = new Thickness(0, 0, 6, 0),
                        Cursor = Cursors.Hand,
                        VerticalAlignment = VerticalAlignment.Center,
                        Child = new TextBlock { Text = "系统设置", FontSize = 10.2, Foreground = BrInkSecondary }
                    };
                    AttachDarkHoverTip(sysPfBtn, "查看 Windows 原生虚拟内存窗口", "打开系统自带性能设置面板核对当前虚拟内存状态");
                    sysPfBtn.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
                    {
                        e.Handled = true;
                        CleanEngine.OpenNativeVirtualMemorySettings();
                    };
                    right.Children.Add(sysPfBtn);
                }

                string shortDestDrive = (string.IsNullOrEmpty(_currentReport.VaultDriveName) ? "D" : _currentReport.VaultDriveName.TrimEnd('\\', ':'));
                bool isWarnBusy = item.IsProcessRunning && !item.IsAlreadyJunction && !item.IsAlreadyRedirected && !item.IsVhdxCompactionRule && !item.IsWslDistroRelocationRule;
                string execLabel;
                if (item.IsOnlinePartitionExtendRule) execLabel = "一键扩容";
                else if (item.IsKnownFolderRedirectRule) execLabel = item.IsAlreadyRedirected ? "迁回 C 盘" : (item.IsProcessRunning ? "重检占用" : ("搬到 " + shortDestDrive + " 盘"));
                else if (item.IsWslDistroRelocationRule) execLabel = "搬到 " + shortDestDrive + " 盘";
                else if (item.IsHibernationRule) execLabel = string.Equals(item.HibernationState, "Off", StringComparison.OrdinalIgnoreCase) ? "恢复休眠" : "关闭休眠";
                else if (item.IsPagefileTuningRule) execLabel = item.IsPagefileAlreadyOffC ? "恢复默认" : ("移到 " + shortDestDrive + " 盘");
                else if (item.IsVhdxCompactionRule) execLabel = "瘦身释放";
                else if (item.IsSqliteVacuumRule) execLabel = "无损紧缩";
                else if (item.IsDriverCleanupRule) execLabel = "删淘汰版";
                else if (item.IsWinSxSCleanupRule) execLabel = item.IsProcessRunning ? "待重启后清" : "直接清理";
                else if (item.IsWindowsOldRule) execLabel = "直接清理";
                else execLabel = item.IsAlreadyJunction ? "迁回 C 盘" : (item.IsProcessRunning ? "重检占用" : ("搬到 " + shortDestDrive + " 盘"));

                Border execBtn;
                if (isWarnBusy)
                {
                    StructuralAdviceItem busyItem = item;
                    ExecutionScope busyScope = _currentScope;
                    string busyRoot = _currentReport.ScopeRoot;
                    string busyVaultDrive = string.IsNullOrEmpty(_currentReport.VaultDriveName) ? "D:\\" : _currentReport.VaultDriveName;
                    long busyReclaimedBytes = 0;
                    string busyResultMsg = "";
                    string closeAppShort;
                    string[] closeProcs;
                    bool canAutoCloseAndMove = CleanEngine.CanGentleCloseStandaloneApp(busyItem, out closeAppShort, out closeProcs);

                    if (busyItem.IsWinSxSCleanupRule)
                    {
                        execBtn = new Border
                        {
                            CornerRadius = new CornerRadius(5.5),
                            Background = BrAmberSoft,
                            Padding = new Thickness(9.5, 4, 9.5, 4),
                            Cursor = Cursors.Hand,
                            VerticalAlignment = VerticalAlignment.Center,
                            Child = new TextBlock
                            {
                                Text = "待重启后清",
                                FontSize = 10.4,
                                FontWeight = FontWeights.SemiBold,
                                Foreground = BrAmberText
                            }
                        };
                        execBtn.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
                        {
                            e.Handled = true;
                            _labBannerStatus = "提示：检测到 Windows 有待重启安装的更新，正常重启电脑后再点「直接清理」即可放心清理旧补丁。";
                            RebuildWorkbenchList();
                        };
                    }
                    else if (canAutoCloseAndMove)
                    {
                        execBtn = CreateProgressActionButton(
                            "关" + closeAppShort + "并搬",
                            BrCrimson,
                            BrCrimsonDark,
                            Brushes.White,
                            84,
                            delegate(Action<double, string> reportProg)
                            {
                                string lockSummary;
                                bool readyNow = _engine.TryGentleCloseStandaloneAppForRelocation(busyItem, reportProg, out lockSummary);
                                if (!readyNow)
                                {
                                    busyResultMsg = "请先手动退出 " + closeAppShort + " 后再试（当前仍有占用：" + lockSummary + "）";
                                    return false;
                                }
                                reportProg(0.38, "正在搬到 " + shortDestDrive + " 盘...");
                                bool okMove = _engine.ExecuteDirectoryJunctionRelocation(busyScope, busyRoot, busyItem, reportProg, out busyResultMsg);
                                if (okMove) busyReclaimedBytes = busyItem.CurrentBytes;
                                return okMove;
                            },
                            delegate(bool okDone)
                            {
                                _labBannerStatus = busyResultMsg;
                                if (okDone)
                                {
                                    CleanEngine.SyncCrossTabStateAfterRelocation(_currentReport, busyItem.TargetPath);
                                    if (busyReclaimedBytes > 0) _kineticChamber.TriggerDetonation(busyReclaimedBytes);
                                    if (busyItem.IsKnownFolderRedirectRule) TriggerScanAsync(busyScope, false);
                                    else { UpdateDriveAndSummaryVisuals(); RebuildWorkbenchList(); }
                                }
                                else RebuildWorkbenchList();
                            });
                    }
                    else
                    {
                        execBtn = CreateProgressActionButton(
                            "已退·点此搬",
                            BrAmberSoft,
                            BrCrimsonSoft,
                            BrAmberText,
                            82,
                            delegate(Action<double, string> reportProg)
                            {
                                reportProg(0.22, "核对占用...");
                                if (busyItem.IsKnownFolderRedirectRule)
                                {
                                    int locks;
                                    string holders;
                                    bool stillLocked = Win32Native.DetectDirectorySubtreeLockers(busyItem.TargetPath, 32, out locks, out holders);
                                    busyItem.IsProcessRunning = stillLocked;
                                    busyItem.BlockingProcessSummary = stillLocked ? holders : "就绪可搬迁";
                                    if (stillLocked)
                                    {
                                        busyResultMsg = "请先关闭正在使用该文件夹的程序后再点搬家（当前占用：" + holders + "）";
                                        return false;
                                    }
                                    reportProg(0.45, "正在搬到 " + shortDestDrive + " 盘...");
                                    bool okKfNow = _engine.ExecuteKnownFolderRedirection(busyScope, busyRoot, busyItem, out busyResultMsg);
                                    if (okKfNow) busyReclaimedBytes = busyItem.CurrentBytes;
                                    return okKfNow;
                                }

                                string lockState;
                                bool nowFree = _engine.RefreshRelocationLockState(busyItem, out lockState);
                                if (!nowFree)
                                {
                                    busyResultMsg = "请先退出对应开发软件后再点此按钮（当前仍运行：" + lockState + "）";
                                    return false;
                                }
                                reportProg(0.45, "正在搬到 " + shortDestDrive + " 盘...");
                                bool okRelocNow = _engine.ExecuteDirectoryJunctionRelocation(busyScope, busyRoot, busyItem, reportProg, out busyResultMsg);
                                if (okRelocNow) busyReclaimedBytes = busyItem.CurrentBytes;
                                return okRelocNow;
                            },
                            delegate(bool okDone)
                            {
                                _labBannerStatus = busyResultMsg;
                                if (okDone)
                                {
                                    CleanEngine.SyncCrossTabStateAfterRelocation(_currentReport, busyItem.TargetPath);
                                    if (busyReclaimedBytes > 0) _kineticChamber.TriggerDetonation(busyReclaimedBytes);
                                    if (busyItem.IsKnownFolderRedirectRule) TriggerScanAsync(busyScope, false);
                                    else { UpdateDriveAndSummaryVisuals(); RebuildWorkbenchList(); }
                                }
                                else RebuildWorkbenchList();
                            });
                    }
                }
                else
                {
                    StructuralAdviceItem capturedItem = item;
                    ExecutionScope capturedScope = _currentScope;
                    string capturedRoot = _currentReport.ScopeRoot;
                    string capturedVaultDrive = string.IsNullOrEmpty(_currentReport.VaultDriveName) ? "D:\\" : _currentReport.VaultDriveName;
                    long asyncReclaimedBytes = 0;
                    string asyncResultMsg = "";
                    bool asyncIsRestore = capturedItem.IsAlreadyJunction || capturedItem.IsAlreadyRedirected;

                    Brush baseBrush = isAlreadyOptimal ? BrInkPrimary : BrCrimson;
                    Brush fillBrush = isAlreadyOptimal
                        ? Freeze(new SolidColorBrush(Color.FromRgb(0x3F, 0x3F, 0x46)))
                        : BrCrimsonDark;

                    TextBlock btnInnerTxt;
                    Border btnInnerFill;
                    execBtn = CreateProgressActionButtonCore(
                        execLabel,
                        baseBrush,
                        fillBrush,
                        Brushes.White,
                        78,
                        out btnInnerFill,
                        out btnInnerTxt,
                        delegate(Action<double, string> reportProg)
                        {
                            if (capturedItem.IsOnlinePartitionExtendRule)
                            {
                                bool okExt = _engine.ExecuteOnlinePartitionExtendViaUac(capturedScope, capturedItem, reportProg, out asyncResultMsg);
                                if (okExt) asyncReclaimedBytes = capturedItem.PotentialSaveBytes;
                                return okExt;
                            }
                            if (capturedItem.IsKnownFolderRedirectRule)
                            {
                                reportProg(0.15, asyncIsRestore ? "正在迁回..." : "正在搬迁...");
                                bool okKf = asyncIsRestore
                                    ? _engine.RollbackKnownFolderRedirection(capturedScope, capturedRoot, capturedItem, out asyncResultMsg)
                                    : _engine.ExecuteKnownFolderRedirection(capturedScope, capturedRoot, capturedItem, out asyncResultMsg);
                                if (okKf) asyncReclaimedBytes = capturedItem.CurrentBytes;
                                return okKf;
                            }
                            if (capturedItem.IsWslDistroRelocationRule)
                            {
                                reportProg(0.14, "导出并搬迁 WSL...");
                                bool okWsl = _engine.ExecuteWslDistroRelocation(capturedScope, capturedItem, out asyncResultMsg);
                                if (okWsl) asyncReclaimedBytes = capturedItem.CurrentBytes;
                                return okWsl;
                            }
                            if (capturedItem.IsHibernationRule)
                            {
                                bool turnOn = string.Equals(capturedItem.HibernationState, "Off", StringComparison.OrdinalIgnoreCase);
                                return _engine.ExecuteHibernationModeViaUac(
                                    capturedScope,
                                    capturedRoot,
                                    turnOn ? "on" : "off",
                                    reportProg,
                                    out asyncReclaimedBytes,
                                    out asyncResultMsg);
                            }
                            if (capturedItem.IsPagefileTuningRule)
                            {
                                return _engine.ExecutePagefileTuningViaUac(
                                    capturedScope,
                                    capturedRoot,
                                    capturedItem.IsPagefileAlreadyOffC ? "auto" : "migrate",
                                    capturedVaultDrive,
                                    reportProg,
                                    out asyncResultMsg);
                            }
                            if (capturedItem.IsVhdxCompactionRule)
                            {
                                return _engine.ExecuteVhdxCompactionViaUac(capturedScope, capturedItem, reportProg, out asyncReclaimedBytes, out asyncResultMsg);
                            }
                            if (capturedItem.IsSqliteVacuumRule)
                            {
                                reportProg(0.28, "原位备份并紧缩空洞页...");
                                return _engine.ExecuteSqliteVacuumAdvice(capturedScope, capturedRoot, capturedItem, out asyncReclaimedBytes, out asyncResultMsg);
                            }
                            if (capturedItem.IsDriverCleanupRule)
                            {
                                bool okDrv = _engine.ExecuteDriverCleanupViaUac(capturedScope, capturedItem, reportProg, out asyncResultMsg);
                                if (okDrv) asyncReclaimedBytes = capturedItem.PotentialSaveBytes;
                                return okDrv;
                            }
                            if (capturedItem.IsWinSxSCleanupRule)
                            {
                                bool okSxs = _engine.ExecuteWinSxSCleanupViaUac(reportProg, out asyncResultMsg);
                                if (okSxs) asyncReclaimedBytes = Math.Max(capturedItem.PotentialSaveBytes, 256L * 1024L * 1024L);
                                return okSxs;
                            }
                            if (capturedItem.IsWindowsOldRule)
                            {
                                bool okOld = _engine.ExecuteWindowsOldCleanupViaUac(capturedScope, capturedItem, reportProg, out asyncResultMsg);
                                if (okOld) asyncReclaimedBytes = capturedItem.PotentialSaveBytes;
                                return okOld;
                            }
                            if (capturedItem.IsAlreadyJunction)
                            {
                                reportProg(0.20, "正在无损迁回...");
                                bool okRb = _engine.RollbackDirectoryJunctionRelocation(capturedScope, capturedRoot, capturedItem, out asyncResultMsg);
                                if (okRb) asyncReclaimedBytes = capturedItem.CurrentBytes;
                                return okRb;
                            }
                            bool okRel = _engine.ExecuteDirectoryJunctionRelocation(capturedScope, capturedRoot, capturedItem, reportProg, out asyncResultMsg);
                            if (okRel) asyncReclaimedBytes = capturedItem.CurrentBytes;
                            return okRel;
                        },
                        delegate(bool okExec)
                        {
                            _labBannerStatus = asyncResultMsg;
                            RefreshLiveCapacitiesAfterRelocation();
                            if (okExec && asyncReclaimedBytes > 0)
                            {
                                if (asyncIsRestore)
                                    _kineticChamber.TriggerImplosionRestore(asyncReclaimedBytes);
                                else
                                {
                                    _kineticChamber.TriggerDetonation(asyncReclaimedBytes);
                                    if (capturedItem.IsHibernationRule || capturedItem.IsWinSxSCleanupRule)
                                        TriggerFullScreenBurstFromChamber();
                                }
                            }
                            if (okExec && !string.IsNullOrEmpty(capturedItem.TargetPath))
                            {
                                CleanEngine.SyncCrossTabStateAfterRelocation(_currentReport, capturedItem.TargetPath);
                            }
                            if (okExec && (capturedItem.IsHibernationRule || capturedItem.IsPagefileTuningRule ||
                                capturedItem.IsVhdxCompactionRule || capturedItem.IsDriverCleanupRule ||
                                capturedItem.IsWinSxSCleanupRule || capturedItem.IsWindowsOldRule ||
                                capturedItem.IsKnownFolderRedirectRule || capturedItem.IsWslDistroRelocationRule ||
                                capturedItem.IsOnlinePartitionExtendRule))
                            {
                                TriggerScanAsync(capturedScope, false);
                            }
                            else
                            {
                                UpdateDriveAndSummaryVisuals();
                                RebuildWorkbenchList();
                            }
                        });

                    if (capturedItem.IsWinSxSCleanupRule || (_demoLabProgressOuter == null && i == 0))
                    {
                        _demoLabProgressOuter = execBtn;
                        _demoLabProgressFill = btnInnerFill;
                        _demoLabProgressText = btnInnerTxt;
                    }
                }
                right.Children.Add(execBtn);

                Border openBtn = new Border
                {
                    CornerRadius = new CornerRadius(5.5),
                    Background = Brushes.White,
                    Padding = new Thickness(8, 4, 8, 4),
                    Margin = new Thickness(5, 0, 0, 0),
                    Cursor = Cursors.Hand,
                    VerticalAlignment = VerticalAlignment.Center,
                    Child = new TextBlock { Text = "目录", FontSize = 10.2, Foreground = BrInkSecondary }
                };
                AttachDarkHoverTip(openBtn, "打开所在目录", item.TargetPath);
                openBtn.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
                {
                    e.Handled = true;
                    OpenFolderInExplorer(item.TargetPath);
                };
                right.Children.Add(openBtn);

                Grid.SetColumn(right, 1);
                g.Children.Add(right);
                card.Child = g;
                _listHost.Children.Add(card);
            }
        }

        /// <summary>
        /// v7.7 触感按压内嵌进度按钮组件：
        /// 点击后按钮自身微幅下压 (Scale 0.968) 并在按钮内部由左向右丝滑铺满进度色带，
        /// 后台异步执行任务不卡界面，即使底层工具处于短暂静默期也会平滑递进反馈。
        /// </summary>
        private Border CreateProgressActionButton(
            string initialText,
            Brush baseBg,
            Brush fillBg,
            Brush textBrush,
            double minWidth,
            Func<Action<double, string>, bool> backgroundWork,
            Action<bool> onCompletedUi)
        {
            Border dummyFill;
            TextBlock dummyTxt;
            return CreateProgressActionButtonCore(
                initialText,
                baseBg,
                fillBg,
                textBrush,
                minWidth,
                out dummyFill,
                out dummyTxt,
                backgroundWork,
                onCompletedUi);
        }

        private Border CreateProgressActionButtonCore(
            string initialText,
            Brush baseBg,
            Brush fillBg,
            Brush textBrush,
            double minWidth,
            out Border outFillBar,
            out TextBlock outLabelTxt,
            Func<Action<double, string>, bool> backgroundWork,
            Action<bool> onCompletedUi)
        {
            ScaleTransform scaleTrans = new ScaleTransform(1.0, 1.0);
            Border btn = new Border
            {
                CornerRadius = new CornerRadius(5.5),
                Background = baseBg,
                MinWidth = minWidth,
                ClipToBounds = true,
                Cursor = Cursors.Hand,
                VerticalAlignment = VerticalAlignment.Center,
                RenderTransformOrigin = new Point(0.5, 0.5),
                RenderTransform = scaleTrans
            };

            Grid inner = new Grid();
            Border fillBar = new Border
            {
                HorizontalAlignment = HorizontalAlignment.Left,
                Width = 0,
                Background = fillBg,
                CornerRadius = new CornerRadius(5.0)
            };
            inner.Children.Add(fillBar);

            Border sheenEdge = new Border
            {
                HorizontalAlignment = HorizontalAlignment.Right,
                Width = 2.5,
                Background = Freeze(new SolidColorBrush(Color.FromArgb(195, 255, 255, 255)))
            };
            fillBar.Child = sheenEdge;

            TextBlock labelTxt = new TextBlock
            {
                Text = initialText,
                FontSize = 10.4,
                FontWeight = FontWeights.SemiBold,
                Foreground = textBrush,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(9.5, 4.2, 9.5, 4.2),
                IsHitTestVisible = false
            };
            inner.Children.Add(labelTxt);
            btn.Child = inner;

            outFillBar = fillBar;
            outLabelTxt = labelTxt;

            bool isRunning = false;
            double currentPct = 0.0;
            DateTime lastRealUpdateUtc = DateTime.UtcNow;

            Action<double, double> animateFillTo = delegate(double targetFraction, double durationMs)
            {
                double clamped = Math.Max(0.0, Math.Min(1.0, targetFraction));
                double fullW = btn.ActualWidth > 20 ? btn.ActualWidth : minWidth;
                DoubleAnimation wAnim = new DoubleAnimation(fullW * clamped, TimeSpan.FromMilliseconds(durationMs));
                wAnim.EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut };
                fillBar.BeginAnimation(FrameworkElement.WidthProperty, wAnim);
            };

            Action<double> animateScaleTo = delegate(double targetScale)
            {
                DoubleAnimation sAnim = new DoubleAnimation(targetScale, TimeSpan.FromMilliseconds(95));
                sAnim.EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut };
                scaleTrans.BeginAnimation(ScaleTransform.ScaleXProperty, sAnim);
                scaleTrans.BeginAnimation(ScaleTransform.ScaleYProperty, sAnim);
            };

            btn.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                if (isRunning) return;
                isRunning = true;
                currentPct = 0.08;
                lastRealUpdateUtc = DateTime.UtcNow;
                Brush pressedWellBg = (baseBg == BrCrimson)
                    ? Freeze(new SolidColorBrush(Color.FromRgb(59, 17, 23)))
                    : Freeze(new SolidColorBrush(Color.FromRgb(228, 228, 231)));
                if (baseBg == BrCrimson)
                {
                    fillBar.Background = BrCrimson;
                }
                btn.Background = pressedWellBg;
                btn.Cursor = Cursors.Wait;
                animateScaleTo(0.965);
                labelTxt.Text = "准备中 8%";
                animateFillTo(currentPct, 110);

                DispatcherTimer creepTimer = new DispatcherTimer();
                creepTimer.Interval = TimeSpan.FromMilliseconds(120);
                creepTimer.Tick += delegate
                {
                    if (!isRunning)
                    {
                        creepTimer.Stop();
                        return;
                    }
                    if ((DateTime.UtcNow - lastRealUpdateUtc).TotalMilliseconds > 260 && currentPct < 0.88)
                    {
                        currentPct = Math.Min(0.88, currentPct + (0.90 - currentPct) * 0.065);
                        animateFillTo(currentPct, 115);
                    }
                };
                creepTimer.Start();

                Action<double, string> reportProgress = delegate(double pct, string statusText)
                {
                    Dispatcher.BeginInvoke(new Action(delegate
                    {
                        if (!isRunning) return;
                        lastRealUpdateUtc = DateTime.UtcNow;
                        double p = Math.Max(currentPct, Math.Min(0.97, pct));
                        currentPct = p;
                        animateFillTo(p, 130);
                        if (!string.IsNullOrEmpty(statusText))
                            labelTxt.Text = statusText;
                    }));
                };

                Task.Factory.StartNew(delegate
                {
                    Stopwatch minFeel = Stopwatch.StartNew();
                    bool ok = false;
                    try
                    {
                        ok = backgroundWork != null && backgroundWork(reportProgress);
                    }
                    catch
                    {
                        ok = false;
                    }

                    // 保证极快完成的指令也能让用户清晰看到按钮按压进度推进到 100% 的丝滑动画
                    long elapsed = minFeel.ElapsedMilliseconds;
                    if (elapsed < 340)
                    {
                        Thread.Sleep((int)(340 - elapsed));
                    }

                    Dispatcher.BeginInvoke(new Action(delegate
                    {
                        creepTimer.Stop();
                        if (ok)
                        {
                            currentPct = 1.0;
                            labelTxt.Text = "✓ 已完成";
                            animateFillTo(1.0, 140);
                            animateScaleTo(1.0);

                            DispatcherTimer doneDelay = new DispatcherTimer();
                            doneDelay.Interval = TimeSpan.FromMilliseconds(260);
                            doneDelay.Tick += delegate
                            {
                                doneDelay.Stop();
                                isRunning = false;
                                btn.Background = baseBg;
                                fillBar.Width = 0;
                                labelTxt.Text = initialText;
                                btn.Cursor = Cursors.Hand;
                                if (onCompletedUi != null) onCompletedUi(true);
                            };
                            doneDelay.Start();
                        }
                        else
                        {
                            isRunning = false;
                            currentPct = 0.0;
                            btn.Background = baseBg;
                            animateFillTo(0.0, 120);
                            animateScaleTo(1.0);
                            labelTxt.Text = initialText;
                            btn.Cursor = Cursors.Hand;
                            if (onCompletedUi != null) onCompletedUi(false);
                        }
                    }));
                });
            };

            return btn;
        }

        private void RefreshLiveCapacitiesAfterRelocation()
        {
            if (_currentReport == null || _currentScope == ExecutionScope.SandboxTargetRange)
                return;
            try
            {
                long totalC, freeC;
                Win32Native.GetDriveCapacity("C:\\", out totalC, out freeC);
                if (totalC > 0)
                {
                    _currentReport.DriveTotalBytes = totalC;
                    _currentReport.DriveFreeBytes = freeC;
                }
                if (!string.IsNullOrEmpty(_currentReport.VaultDriveName))
                {
                    long totalV, freeV;
                    Win32Native.GetDriveCapacity(_currentReport.VaultDriveName, out totalV, out freeV);
                    if (totalV > 0)
                    {
                        _currentReport.VaultDriveFreeBytes = freeV;
                    }
                }
            }
            catch { }
        }

        private void BuildVaultAndLockView()
        {
            int batchCount = _currentReport.VaultBatches != null ? _currentReport.VaultBatches.Count : 0;
            int retentionDays = _currentReport.VaultRetentionDays > 0 ? _currentReport.VaultRetentionDays : 14;
            string activeVaultDir = !string.IsNullOrEmpty(_currentReport.ActiveVaultRoot)
                ? _currentReport.ActiveVaultRoot
                : CleanEngine.GetDefaultVaultRoot(_currentScope, _currentReport.ScopeRoot);

            _txtWorkbenchHeader.Text = string.Format("指定后悔仓 ({0} 批) & 保护白名单", batchCount);
            _txtSelectedScoreBreakdown.Text = "";

            // 1. 指定后悔仓目录 + 到期提醒天数设置条
            Border cfgBar = new Border
            {
                CornerRadius = new CornerRadius(10),
                Background = BrSoftGrey,
                Padding = new Thickness(12, 8, 12, 8),
                Margin = new Thickness(0, 2, 0, 8)
            };
            Grid cg = new Grid();
            cg.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            cg.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            cg.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            cg.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            StackPanel pathRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            pathRow.Children.Add(new TextBlock
            {
                Text = "仓位: " + activeVaultDir,
                FontSize = 11.8,
                FontWeight = FontWeights.SemiBold,
                Foreground = BrInkPrimary,
                MaxWidth = 310,
                TextTrimming = TextTrimming.CharacterEllipsis
            });
            BindClickDetailOnDescription(pathRow, "指定跨盘后悔仓目录", "所有迁出文件均集中存放在此非 C: 盘目录中，到达设定天数后自动生成清理建议清单。\n当前路径: " + activeVaultDir, null);
            Grid.SetColumn(pathRow, 0);
            cg.Children.Add(pathRow);

            Border btnPickDir = new Border
            {
                CornerRadius = new CornerRadius(6),
                Background = Brushes.White,
                BorderBrush = new SolidColorBrush(Color.FromRgb(0xD4, 0xD4, 0xD8)),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(9, 4, 9, 4),
                Margin = new Thickness(6, 0, 5, 0),
                Cursor = Cursors.Hand,
                Child = new TextBlock { Text = "指定目录", FontSize = 11.0, FontWeight = FontWeights.Medium, Foreground = BrInkPrimary }
            };
            AttachDarkHoverTip(btnPickDir, "自定义后悔仓位置", "选择 D: / E: 等任意非 C: 盘文件夹作为统一后悔仓目录");
            btnPickDir.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                IntPtr hwnd = new WindowInteropHelper(this).Handle;
                string picked = Win32Native.PickFolderDialog(hwnd, "请选择非 C: 盘文件夹作为敏清指定后悔仓");
                if (!string.IsNullOrEmpty(picked))
                {
                    if (picked.StartsWith("C:\\", StringComparison.OrdinalIgnoreCase))
                    {
                        MessageBox.Show(this, "请选择 D: / E: 等非 C: 盘目录，以免占用系统盘空间。", "敏清 SwiftClean", MessageBoxButton.OK, MessageBoxImage.Information);
                        return;
                    }
                    string finalVault = picked.IndexOf("后悔仓", StringComparison.OrdinalIgnoreCase) >= 0 || picked.IndexOf("SwiftClean", StringComparison.OrdinalIgnoreCase) >= 0
                        ? picked
                        : System.IO.Path.Combine(picked, "SwiftClean_后悔仓");
                    try { Directory.CreateDirectory(finalVault); } catch { }
                    VaultSettings cfg = CleanEngine.LoadVaultSettings(_currentScope);
                    cfg.CustomVaultRoot = finalVault;
                    CleanEngine.SaveVaultSettings(_currentScope, cfg);
                    _engine.LoadVaultBatchHistory(_currentScope, _currentReport.ScopeRoot, _currentReport);
                    UpdateDriveAndSummaryVisuals();
                    RebuildWorkbenchList();
                }
            };
            Grid.SetColumn(btnPickDir, 1);
            cg.Children.Add(btnPickDir);

            Border btnOpenVaultDir = new Border
            {
                CornerRadius = new CornerRadius(6),
                Background = Brushes.White,
                Padding = new Thickness(8, 4, 8, 4),
                Margin = new Thickness(0, 0, 10, 0),
                Cursor = Cursors.Hand,
                Child = new TextBlock { Text = "打开", FontSize = 11.0, Foreground = BrInkSecondary }
            };
            btnOpenVaultDir.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                try { Directory.CreateDirectory(activeVaultDir); } catch { }
                OpenFolderInExplorer(activeVaultDir);
            };
            Grid.SetColumn(btnOpenVaultDir, 2);
            cg.Children.Add(btnOpenVaultDir);

            StackPanel daysBar = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            daysBar.Children.Add(new TextBlock
            {
                Text = "到期建议:",
                FontSize = 11.0,
                Foreground = BrInkSecondary,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 5, 0)
            });
            int[] dayChoices = new int[] { 7, 14, 30 };
            for (int d = 0; d < dayChoices.Length; d++)
            {
                int dayVal = dayChoices[d];
                bool isSelDay = (retentionDays == dayVal);
                Border dPill = new Border
                {
                    CornerRadius = new CornerRadius(5),
                    Background = isSelDay ? BrInkPrimary : Brushes.White,
                    Padding = new Thickness(7, 3, 7, 3),
                    Margin = new Thickness(2, 0, 0, 0),
                    Cursor = Cursors.Hand,
                    Child = new TextBlock
                    {
                        Text = dayVal + "天",
                        FontSize = 10.6,
                        FontWeight = isSelDay ? FontWeights.SemiBold : FontWeights.Normal,
                        Foreground = isSelDay ? Brushes.White : BrInkSecondary
                    }
                };
                dPill.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
                {
                    e.Handled = true;
                    VaultSettings cfg = CleanEngine.LoadVaultSettings(_currentScope);
                    cfg.RetentionDays = dayVal;
                    CleanEngine.SaveVaultSettings(_currentScope, cfg);
                    _engine.LoadVaultBatchHistory(_currentScope, _currentReport.ScopeRoot, _currentReport);
                    RebuildWorkbenchList();
                };
                daysBar.Children.Add(dPill);
            }
            Grid.SetColumn(daysBar, 3);
            cg.Children.Add(daysBar);
            cfgBar.Child = cg;
            _listHost.Children.Add(cfgBar);

            // 2. 到期清理建议清单横幅（当存在达到保留天数的批次时自动置顶弹出）
            if (_currentReport.ExpiredVaultBatchCount > 0)
            {
                Border dueCard = new Border
                {
                    CornerRadius = new CornerRadius(10),
                    Background = BrCrimsonSoft,
                    BorderBrush = new SolidColorBrush(Color.FromRgb(0xFC, 0xA5, 0xA5)),
                    BorderThickness = new Thickness(1),
                    Padding = new Thickness(12, 8, 12, 8),
                    Margin = new Thickness(0, 0, 0, 8)
                };
                Grid dg = new Grid();
                dg.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                dg.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                dg.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                dg.Children.Add(new TextBlock
                {
                    Text = string.Format("到期建议清单  ·  {0} 批已满 {1} 天 ({2})", _currentReport.ExpiredVaultBatchCount, retentionDays, ByteFormatter.Format(_currentReport.ExpiredVaultBytes)),
                    FontSize = 12.0,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = BrCrimsonDark,
                    VerticalAlignment = VerticalAlignment.Center
                });

                Border btnSnooze = new Border
                {
                    CornerRadius = new CornerRadius(6),
                    Background = Brushes.White,
                    Padding = new Thickness(9, 4, 9, 4),
                    Margin = new Thickness(8, 0, 6, 0),
                    Cursor = Cursors.Hand,
                    Child = new TextBlock { Text = "延后 7 天", FontSize = 11.0, Foreground = BrInkPrimary }
                };
                btnSnooze.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
                {
                    e.Handled = true;
                    _engine.SnoozeExpiredVaultBatches(_currentReport.VaultBatches, 7);
                    _engine.LoadVaultBatchHistory(_currentScope, _currentReport.ScopeRoot, _currentReport);
                    RebuildWorkbenchList();
                };
                Grid.SetColumn(btnSnooze, 1);
                dg.Children.Add(btnSnooze);

                int purgedCount = 0;
                long purgedFreed = 0;
                Border btnPurgeDue = CreateProgressActionButton(
                    "一键彻底删除到期项",
                    BrCrimson,
                    BrCrimsonDark,
                    Brushes.White,
                    116,
                    delegate(Action<double, string> reportProg)
                    {
                        reportProg(0.32, "正在清理到期项...");
                        purgedCount = _engine.PurgeExpiredVaultBatches(_currentReport.VaultBatches, out purgedFreed);
                        reportProg(0.92, "更新仓位记录...");
                        return purgedCount > 0;
                    },
                    delegate(bool okPurge)
                    {
                        if (okPurge)
                        {
                            _engine.LoadVaultBatchHistory(_currentScope, _currentReport.ScopeRoot, _currentReport);
                            UpdateDriveAndSummaryVisuals();
                            RebuildWorkbenchList();
                        }
                    });
                Grid.SetColumn(btnPurgeDue, 2);
                dg.Children.Add(btnPurgeDue);
                dueCard.Child = dg;
                _listHost.Children.Add(dueCard);
            }

            if (batchCount == 0)
            {
                Border emptyVault = new Border
                {
                    CornerRadius = new CornerRadius(9),
                    Background = Brushes.White,
                    BorderBrush = BrDivider,
                    BorderThickness = new Thickness(0, 0, 0, 1),
                    Padding = new Thickness(12, 10, 12, 10),
                    Margin = new Thickness(0, 0, 0, 8),
                    Child = new TextBlock
                    {
                        Text = "当前后悔仓为空",
                        FontSize = 12.0,
                        Foreground = BrInkMuted
                    }
                };
                _listHost.Children.Add(emptyVault);
            }
            else
            {
                for (int i = 0; i < _currentReport.VaultBatches.Count; i++)
                {
                    VaultBatchSummary vb = _currentReport.VaultBatches[i];
                    Border bCard = new Border
                    {
                        CornerRadius = new CornerRadius(9),
                        Background = Brushes.White,
                        BorderBrush = BrDivider,
                        BorderThickness = new Thickness(0, 0, 0, 1),
                        Padding = new Thickness(10, 9, 10, 9),
                        Margin = new Thickness(0, 1, 0, 3)
                    };
                    AttachDarkHoverTip(
                        bCard,
                        "批次 #" + vb.BatchId,
                        "包含: " + vb.SampleNamesSummary
                        + "\n转入时间: " + vb.CreatedAtDisplay
                        + "\n存放位置: " + vb.VaultFolder);

                    Grid bg = new Grid();
                    bg.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                    bg.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                    bg.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                    Border agePill = new Border
                    {
                        CornerRadius = new CornerRadius(5),
                        Background = vb.IsExpiredAdvisoryDue ? BrCrimsonSoft : BrSoftGrey,
                        Padding = new Thickness(7, 3, 7, 3),
                        Margin = new Thickness(0, 0, 9, 0),
                        VerticalAlignment = VerticalAlignment.Center,
                        Child = new TextBlock
                        {
                            Text = vb.IsExpiredAdvisoryDue
                                ? string.Format("已满 {0}天 · 建议删除", vb.AgeDays)
                                : string.Format("已存 {0}天 · 剩 {1}天", vb.AgeDays, vb.RemainingDays),
                            FontSize = 10.6,
                            FontWeight = FontWeights.SemiBold,
                            Foreground = vb.IsExpiredAdvisoryDue ? BrCrimsonDark : BrInkSecondary
                        }
                    };
                    Grid.SetColumn(agePill, 0);
                    bg.Children.Add(agePill);

                    StackPanel bMid = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                    bMid.Children.Add(new TextBlock
                    {
                        Text = vb.SampleNamesSummary,
                        FontSize = 12.6,
                        FontWeight = FontWeights.SemiBold,
                        Foreground = BrInkPrimary,
                        MaxWidth = 285,
                        TextTrimming = TextTrimming.CharacterEllipsis
                    });
                    bMid.Children.Add(new TextBlock
                    {
                        Text = ByteFormatter.Format(vb.TotalBytes),
                        FontSize = 12.2,
                        FontWeight = FontWeights.Bold,
                        Foreground = BrCrimsonDark,
                        Margin = new Thickness(10, 0, 0, 0),
                        VerticalAlignment = VerticalAlignment.Center
                    });
                    BindClickDetailOnDescription(
                        bMid,
                        "批次 #" + vb.BatchId,
                        "包含: " + vb.SampleNamesSummary
                        + "\n转入时间: " + vb.CreatedAtDisplay
                        + "\n存放位置: " + vb.VaultFolder,
                        null);
                    Grid.SetColumn(bMid, 1);
                    bg.Children.Add(bMid);

                    StackPanel bRight = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                    VaultBatchSummary capturedBatch = vb;
                    string mfPath = capturedBatch.ManifestPath;
                    long restoredBytesAsync = 0;
                    int restoredCntAsync = 0;

                    Border btnRestore = CreateProgressActionButton(
                        "原路归位",
                        BrInkPrimary,
                        Freeze(new SolidColorBrush(Color.FromRgb(0x3F, 0x3F, 0x46))),
                        Brushes.White,
                        76,
                        delegate(Action<double, string> reportProg)
                        {
                            reportProg(0.25, "归位中 25%");
                            restoredCntAsync = _engine.RestoreVaultBatch(mfPath, out restoredBytesAsync);
                            reportProg(0.92, "校验文件...");
                            return restoredCntAsync > 0 || restoredBytesAsync > 0 || !File.Exists(mfPath);
                        },
                        delegate(bool okRest)
                        {
                            if (_currentReport != null)
                            {
                                if (!File.Exists(mfPath) && _currentReport.VaultBatches != null)
                                {
                                    _currentReport.VaultBatches.Remove(capturedBatch);
                                }
                                _engine.LoadVaultBatchHistory(_currentScope, _currentReport.ScopeRoot, _currentReport);
                                long totalB, freeB;
                                Win32Native.GetDriveCapacity("C:\\", out totalB, out freeB);
                                if (totalB > 0)
                                {
                                    _currentReport.DriveTotalBytes = totalB;
                                    _currentReport.DriveFreeBytes = freeB;
                                }
                            }
                            if (restoredCntAsync > 0 || restoredBytesAsync > 0)
                            {
                                _kineticChamber.TriggerImplosionRestore(Math.Max(restoredBytesAsync, 1024L));
                            }
                            UpdateDriveAndSummaryVisuals();
                            RebuildWorkbenchList();
                        });
                    AttachDarkHoverTip(btnRestore, "一键原路归位", "将该批备份文件完整放回原来的位置，恢复后本条记录自动消失");
                    bRight.Children.Add(btnRestore);

                    Border btnPurge = new Border
                    {
                        CornerRadius = new CornerRadius(6),
                        Background = BrSoftGrey,
                        Padding = new Thickness(9, 4, 9, 4),
                        Margin = new Thickness(6, 0, 0, 0),
                        Cursor = Cursors.Hand,
                        Child = new TextBlock { Text = "彻底删除", FontSize = 11.0, Foreground = BrCrimsonDark }
                    };
                    btnPurge.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
                    {
                        e.Handled = true;
                        long freed;
                        if (_engine.PurgeVaultBatchPermanently(vb, out freed))
                        {
                            _engine.LoadVaultBatchHistory(_currentScope, _currentReport.ScopeRoot, _currentReport);
                            UpdateDriveAndSummaryVisuals();
                            RebuildWorkbenchList();
                        }
                    };
                    bRight.Children.Add(btnPurge);

                    Grid.SetColumn(bRight, 2);
                    bg.Children.Add(bRight);
                    bCard.Child = bg;
                    _listHost.Children.Add(bCard);
                }
            }

            // 下半区展示 L0 免碰保护项（同样为极简一行式）
            for (int i = 0; i < _currentReport.Candidates.Count; i++)
            {
                if (_currentReport.Candidates[i].IsLocked)
                {
                    _listHost.Children.Add(BuildCandidateRow(_currentReport.Candidates[i]));
                }
            }
        }

        private void UpdateSelectedScoreText()
        {
            if (_txtSelectedScoreBreakdown == null) return;
            if (_activeNavPage == "CLEAN")
            {
                if (_currentReport != null && !string.IsNullOrEmpty(_currentReport.ReverseVerifySummary))
                {
                    _txtSelectedScoreBreakdown.Foreground = Freeze(new SolidColorBrush(Color.FromRgb(0x16, 0x65, 0x34)));
                    _txtSelectedScoreBreakdown.Text = string.Format("{0} · {1:F1}s", _currentReport.ReverseVerifySummary, _currentReport.ElapsedMs / 1000.0);
                }
                else
                {
                    _txtSelectedScoreBreakdown.Text = "";
                }
            }
        }

        private static void OpenFolderInExplorer(string targetPath)
        {
            if (string.IsNullOrEmpty(targetPath)) return;
            try
            {
                if (Directory.Exists(targetPath))
                {
                    Process.Start("explorer.exe", "\"" + targetPath + "\"");
                }
                else if (File.Exists(targetPath))
                {
                    Process.Start("explorer.exe", "/select,\"" + targetPath + "\"");
                }
                else
                {
                    string parent = System.IO.Path.GetDirectoryName(targetPath);
                    if (!string.IsNullOrEmpty(parent) && Directory.Exists(parent))
                        Process.Start("explorer.exe", "\"" + parent + "\"");
                }
            }
            catch
            {
            }
        }

        // ==================== 0.8s 按住粉碎蓄力与粒子爆发逻辑 ====================
        private void SetCrimsonPressScale(double scale)
        {
            if (_btnHoldCrimson == null) return;
            ScaleTransform st = _btnHoldCrimson.RenderTransform as ScaleTransform;
            if (st == null) return;
            DoubleAnimation anim = new DoubleAnimation(scale, TimeSpan.FromMilliseconds(95));
            anim.EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut };
            st.BeginAnimation(ScaleTransform.ScaleXProperty, anim);
            st.BeginAnimation(ScaleTransform.ScaleYProperty, anim);
        }

        private void OnHoldButtonDown(object sender, MouseButtonEventArgs e)
        {
            e.Handled = true;
            if (_currentReport == null || _isScanning || _isAutoRunningCrimson) return;

            bool hasSelected = false;
            for (int i = 0; i < _currentReport.Candidates.Count; i++)
            {
                ScanCandidate c = _currentReport.Candidates[i];
                if (c.IsChecked && !c.IsLocked && !c.IsExecuted)
                {
                    hasSelected = true;
                    break;
                }
            }

            if (!hasSelected)
            {
                if (_isExecutingClean) return;
                TriggerScanAsync(_currentScope, _currentScope == ExecutionScope.SandboxTargetRange);
                return;
            }
            if (_isScanning || _isExecutingClean) return;

            SetCrimsonPressScale(0.972);

            // 默认「迁入后悔仓」安全模式下无需长按蓄力：单击即可启动按钮内按压式平滑进度条直接清理！
            if (_useSafeVaultMode)
            {
                _isAutoRunningCrimson = true;
                _isHoldingShred = true;
                _holdStartUtc = DateTime.UtcNow;
                if (!_holdLoopHooked)
                {
                    CompositionTarget.Rendering += OnHoldFrameTick;
                    _holdLoopHooked = true;
                }
                return;
            }

            _isHoldingShred = true;
            _holdStartUtc = DateTime.UtcNow;
            _btnHoldCrimson.CaptureMouse();

            if (!_holdLoopHooked)
            {
                CompositionTarget.Rendering += OnHoldFrameTick;
                _holdLoopHooked = true;
            }
        }

        private void OnHoldButtonUp(object sender, MouseButtonEventArgs e)
        {
            e.Handled = true;
            if (_isAutoRunningCrimson) return;
            CancelHoldCharge();
        }

        private void OnHoldButtonLeave(object sender, MouseEventArgs e)
        {
            if (_isAutoRunningCrimson) return;
            if (_isHoldingShred && e.LeftButton == MouseButtonState.Released)
                CancelHoldCharge();
        }

        private void CancelHoldCharge()
        {
            if (!_isHoldingShred) return;
            _isHoldingShred = false;
            _isAutoRunningCrimson = false;
            SetCrimsonPressScale(1.0);
            if (_btnHoldCrimson.IsMouseCaptured)
                _btnHoldCrimson.ReleaseMouseCapture();

            if (_holdLoopHooked)
            {
                CompositionTarget.Rendering -= OnHoldFrameTick;
                _holdLoopHooked = false;
            }

            _holdProgressFill.Width = 0;
            UpdateDriveAndSummaryVisuals();
            _kineticChamber.SetHoldProgress(0.0, GetCurrentlyCheckedBytes());
        }

        private long GetCurrentlyCheckedBytes()
        {
            if (_currentReport == null) return 0;
            long sum = 0;
            for (int i = 0; i < _currentReport.Candidates.Count; i++)
            {
                ScanCandidate c = _currentReport.Candidates[i];
                if (c.IsChecked && !c.IsLocked && !c.IsExecuted)
                    sum += c.EffectiveSaveBytes;
            }
            return sum;
        }

        private void OnHoldFrameTick(object sender, EventArgs e)
        {
            if (!_isHoldingShred) return;
            double duration = _isAutoRunningCrimson ? 460.0 : HoldDurationMs;
            double elapsed = (DateTime.UtcNow - _holdStartUtc).TotalMilliseconds;
            double p = Math.Max(0.0, Math.Min(1.0, elapsed / duration));

            double fullW = _btnHoldCrimson.ActualWidth > 10 ? _btnHoldCrimson.ActualWidth : 280;
            _holdProgressFill.Width = fullW * p;
            _txtHoldAction.Text = string.Format("正在清理释放  {0}%", (int)Math.Round(p * 100.0));
            _kineticChamber.SetHoldProgress(p, GetCurrentlyCheckedBytes());

            if (p >= 1.0)
            {
                CancelHoldCharge();
                ExecuteShreddingNow();
            }
        }

        private void ExecuteShreddingNow()
        {
            if (_currentReport == null || _isExecutingClean) return;
            _isExecutingClean = true;
            ScanReport reportRef = _currentReport;
            bool safeModeSnap = _useSafeVaultMode;
            if (_txtHoldAction != null)
                _txtHoldAction.Text = "正在后台安全释放空间，请稍候...";

            Task.Run(delegate
            {
                ExecutionResult res = _engine.ExecuteSelected(reportRef, safeModeSnap);
                long totalB = 0, freeB = 0;
                Win32Native.GetDriveCapacity("C:\\", out totalB, out freeB);

                Dispatcher.BeginInvoke(new Action(delegate
                {
                    _isExecutingClean = false;
                    if (!string.IsNullOrEmpty(res.VaultManifestPath))
                        _lastVaultManifestPath = res.VaultManifestPath;

                    if (totalB > 0 && _currentReport != null)
                    {
                        _currentReport.DriveTotalBytes = totalB;
                        _currentReport.DriveFreeBytes = freeB;
                    }

                    UpdateDriveAndSummaryVisuals();
                    RebuildWorkbenchList();

                    if (!res.Success && !string.IsNullOrEmpty(res.Message))
                    {
                        MessageBox.Show(this, res.Message, "敏清 SwiftClean · 安全拦截提示", MessageBoxButton.OK, MessageBoxImage.Information);
                        return;
                    }

                    _kineticChamber.TriggerDetonation(res.ReclaimedPhysicalBytes);
                    TriggerFullScreenBurstFromChamber();
                }));
            });
        }

        private void OnUndoVaultClick(object sender, MouseButtonEventArgs e)
        {
            e.Handled = true;
            string mf = _lastVaultManifestPath;
            if (string.IsNullOrEmpty(mf) && _currentReport != null && _currentReport.VaultBatches != null && _currentReport.VaultBatches.Count > 0)
            {
                SwitchNavPage("VAULT");
                return;
            }
            if (string.IsNullOrEmpty(mf)) return;

            string targetMf = mf;
            _lastVaultManifestPath = null;
            Task.Factory.StartNew(delegate
            {
                long restoredBytes = 0;
                int cnt = _engine.RestoreVaultBatch(targetMf, out restoredBytes);
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (_currentReport != null)
                    {
                        _engine.LoadVaultBatchHistory(_currentScope, _currentReport.ScopeRoot, _currentReport);
                        long totalB, freeB;
                        Win32Native.GetDriveCapacity("C:\\", out totalB, out freeB);
                        if (totalB > 0)
                        {
                            _currentReport.DriveTotalBytes = totalB;
                            _currentReport.DriveFreeBytes = freeB;
                        }
                    }
                    if (cnt > 0 || restoredBytes > 0)
                    {
                        _kineticChamber.TriggerImplosionRestore(Math.Max(restoredBytes, 1024L));
                    }
                    UpdateDriveAndSummaryVisuals();
                    RebuildWorkbenchList();
                }));
            });
        }

        private static UIElement MakeManualBookIcon(Color strokeColor)
        {
            Canvas c = new Canvas { Width = 18, Height = 18, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            Brush br = Freeze(new SolidColorBrush(strokeColor));
            c.Children.Add(new Path
            {
                Data = Geometry.Parse("M 2.5,4.2 C 5.2,3.4 7.6,4.0 9,5.3 C 10.4,4.0 12.8,3.4 15.5,4.2 V 14.3 C 12.8,13.5 10.4,14.1 9,15.3 C 7.6,14.1 5.2,13.5 2.5,14.3 Z M 9,5.3 V 15.3"),
                Stroke = br,
                StrokeThickness = 1.5,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                StrokeLineJoin = PenLineJoin.Round
            });
            return c;
        }

        private void ShowManualModal(bool visible)
        {
            if (_manualModalOverlay != null)
            {
                _manualModalOverlay.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
            }
            if (_btnManualRail != null)
            {
                _btnManualRail.Background = visible
                    ? new SolidColorBrush(Color.FromRgb(0x28, 0x28, 0x32))
                    : Brushes.Transparent;
                _btnManualRail.Child = MakeManualBookIcon(visible ? Colors.White : Color.FromRgb(0xB4, 0xB4, 0xBE));
            }
        }

        private TextBlock _txtOpenHtmlBtnLabel;

        private void OpenExternalHtmlManual(string sectionAnchor)
        {
            try
            {
                string exeDir = AppDomain.CurrentDomain.BaseDirectory;
                string[] candidates = new string[]
                {
                    System.IO.Path.Combine(exeDir, "使用手册_敏清SwiftClean图文指南.html"),
                    System.IO.Path.Combine(exeDir, "UserManual.html"),
                    System.IO.Path.Combine(exeDir, "docs\\使用手册_敏清SwiftClean图文指南.html"),
                    System.IO.Path.GetFullPath(System.IO.Path.Combine(exeDir, "..\\docs\\使用手册_敏清SwiftClean图文指南.html")),
                    System.IO.Path.GetFullPath(System.IO.Path.Combine(exeDir, "..\\使用手册_敏清SwiftClean图文指南.html"))
                };

                string foundHtml = null;
                for (int i = 0; i < candidates.Length; i++)
                {
                    if (File.Exists(candidates[i]))
                    {
                        foundHtml = candidates[i];
                        break;
                    }
                }

                // 若用户仅单独复制了单文件 SwiftClean.exe（如放到桌面或在压缩包预览中直接双击运行），自动从内嵌 GZip 资源释放离线手册
                if (string.IsNullOrEmpty(foundHtml))
                {
                    foundHtml = Win32Native.ExtractEmbeddedUserManualFallback(null);
                }

                if (!string.IsNullOrEmpty(foundHtml))
                {
                    bool launched = Win32Native.LaunchLocalHtmlDocument(foundHtml, sectionAnchor);
                    if (launched && _txtOpenHtmlBtnLabel != null)
                    {
                        _txtOpenHtmlBtnLabel.Text = "✓ 已在默认浏览器打开手册";
                        DispatcherTimer t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1800) };
                        t.Tick += delegate
                        {
                            t.Stop();
                            if (_txtOpenHtmlBtnLabel != null)
                                _txtOpenHtmlBtnLabel.Text = "打开高清截图 + GIF 动图手册 ↗";
                        };
                        t.Start();
                    }
                }
            }
            catch { }
        }

        private Border BuildManualModalOverlay()
        {
            Border backdrop = new Border
            {
                CornerRadius = new CornerRadius(24),
                Background = Freeze(new SolidColorBrush(Color.FromArgb(0x78, 0x0C, 0x0C, 0x10))),
                Visibility = Visibility.Collapsed
            };
            backdrop.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                if (ReferenceEquals(e.OriginalSource, backdrop))
                {
                    e.Handled = true;
                    ShowManualModal(false);
                }
            };

            Border dialog = new Border
            {
                Width = 860,
                Height = 590,
                CornerRadius = new CornerRadius(18),
                Background = Brushes.White,
                BorderBrush = Freeze(new SolidColorBrush(Color.FromRgb(0xE4, 0xE4, 0xEA))),
                BorderThickness = new Thickness(1),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            dialog.Effect = new DropShadowEffect
            {
                BlurRadius = 36,
                ShadowDepth = 12,
                Direction = 270,
                Color = Colors.Black,
                Opacity = 0.26
            };
            dialog.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                if (e.ChangedButton == MouseButton.Left && e.ClickCount == 1 &&
                    !IsInteractiveElementHit(e.OriginalSource as DependencyObject, dialog))
                {
                    BeginSmoothWindowDrag();
                }
            };

            Grid mainGrid = new Grid();
            mainGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            mainGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            // 顶栏：手册标题 + 右侧「打开高清截图 + GIF 动图完整手册」按钮 + 关闭按钮
            Border headerBar = new Border
            {
                BorderBrush = Freeze(new SolidColorBrush(Color.FromRgb(0xEE, 0xF0, 0xF4))),
                BorderThickness = new Thickness(0, 0, 0, 1),
                Padding = new Thickness(24, 15, 20, 14)
            };
            Grid hg = new Grid();
            hg.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            hg.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            hg.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            StackPanel titleStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            titleStack.Children.Add(new TextBlock
            {
                Text = "敏清 SwiftClean · 全界面使用手册与按钮速查字典",
                FontSize = 15.5,
                FontWeight = FontWeights.Bold,
                Foreground = Freeze(new SolidColorBrush(Color.FromRgb(0x16, 0x18, 0x1D)))
            });
            titleStack.Children.Add(new TextBlock
            {
                Text = "点击左侧目录切换各界面详解 · 点击右侧红色按钮可在浏览器查看带高清截图与 GIF 动图的完整版",
                FontSize = 11.2,
                Foreground = Freeze(new SolidColorBrush(Color.FromRgb(0x71, 0x71, 0x7A))),
                Margin = new Thickness(0, 3, 0, 0)
            });
            Grid.SetColumn(titleStack, 0);
            hg.Children.Add(titleStack);

            _txtOpenHtmlBtnLabel = new TextBlock
            {
                Text = "打开高清截图 + GIF 动图手册 ↗",
                FontSize = 11.8,
                FontWeight = FontWeights.SemiBold,
                Foreground = Brushes.White
            };
            Border btnOpenHtml = new Border
            {
                CornerRadius = new CornerRadius(9),
                Background = BrCrimson,
                Padding = new Thickness(13, 7, 13, 7),
                Margin = new Thickness(0, 0, 10, 0),
                Cursor = Cursors.Hand,
                VerticalAlignment = VerticalAlignment.Center,
                Child = _txtOpenHtmlBtnLabel
            };
            btnOpenHtml.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                OpenExternalHtmlManual("ch" + (_activeManualChapterIdx + 1));
            };
            Grid.SetColumn(btnOpenHtml, 1);
            hg.Children.Add(btnOpenHtml);

            Border btnClose = new Border
            {
                Width = 30,
                Height = 30,
                CornerRadius = new CornerRadius(8),
                Background = Freeze(new SolidColorBrush(Color.FromRgb(0xF4, 0xF4, 0xF6))),
                Cursor = Cursors.Hand,
                VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock
                {
                    Text = "✕",
                    FontSize = 13,
                    Foreground = Freeze(new SolidColorBrush(Color.FromRgb(0x52, 0x52, 0x5B))),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                }
            };
            btnClose.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                ShowManualModal(false);
            };
            Grid.SetColumn(btnClose, 2);
            hg.Children.Add(btnClose);

            headerBar.Child = hg;
            Grid.SetRow(headerBar, 0);
            mainGrid.Children.Add(headerBar);

            // 主体双栏：左侧 218px 章节目录 + 右侧滚动详情区
            Grid bodyGrid = new Grid();
            bodyGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(218) });
            bodyGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            Border tocPane = new Border
            {
                Background = Freeze(new SolidColorBrush(Color.FromRgb(0xFA, 0xF9, 0xF7))),
                BorderBrush = Freeze(new SolidColorBrush(Color.FromRgb(0xEE, 0xF0, 0xF4))),
                BorderThickness = new Thickness(0, 0, 1, 0),
                CornerRadius = new CornerRadius(0, 0, 0, 18),
                Padding = new Thickness(12, 14, 12, 14)
            };
            StackPanel tocStack = new StackPanel();
            tocStack.Children.Add(new TextBlock
            {
                Text = "手册章节目录 (TOC)",
                FontSize = 10.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = Freeze(new SolidColorBrush(Color.FromRgb(0x8E, 0x8E, 0x98))),
                Margin = new Thickness(8, 0, 0, 8)
            });

            string[][] chapters = new string[][]
            {
                new string[] { "01 · 三步极速上手", "首次打开 · 体检 · 安全释放" },
                new string[] { "02 · 顶栏与左中总览栏", "纸面抽拉 · 分级胶囊 · 涡流球" },
                new string[] { "03 · 共识清理工作台", "后悔仓开关 · 明细抽屉 · WOF" },
                new string[] { "04 · 全盘透视与查重雷达", "未知大目录 · 重复包 · 7日追凶" },
                new string[] { "05 · 存储扩展实验室", "休眠分页调优 · 飞书微信搬D盘" },
                new string[] { "06 · 后悔归位与安全铁锁", "原路还原 · 断电自愈 · 7重门禁" }
            };

            _manualTocBorders.Clear();
            for (int i = 0; i < chapters.Length; i++)
            {
                int captureIdx = i;
                Border itemBorder = new Border
                {
                    CornerRadius = new CornerRadius(10),
                    Padding = new Thickness(11, 9, 11, 9),
                    Margin = new Thickness(0, 0, 0, 5),
                    Cursor = Cursors.Hand,
                    Background = Brushes.Transparent
                };
                StackPanel sp = new StackPanel();
                sp.Children.Add(new TextBlock
                {
                    Text = chapters[i][0],
                    FontSize = 12.2,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = Freeze(new SolidColorBrush(Color.FromRgb(0x1F, 0x21, 0x26)))
                });
                sp.Children.Add(new TextBlock
                {
                    Text = chapters[i][1],
                    FontSize = 10.5,
                    Foreground = Freeze(new SolidColorBrush(Color.FromRgb(0x71, 0x71, 0x7A))),
                    Margin = new Thickness(0, 2, 0, 0)
                });
                itemBorder.Child = sp;
                itemBorder.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
                {
                    e.Handled = true;
                    SelectManualChapter(captureIdx);
                };
                _manualTocBorders.Add(itemBorder);
                tocStack.Children.Add(itemBorder);
            }
            tocPane.Child = tocStack;
            Grid.SetColumn(tocPane, 0);
            bodyGrid.Children.Add(tocPane);

            ScrollViewer contentScroll = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Padding = new Thickness(24, 18, 24, 20)
            };
            _manualBodyHost = new StackPanel();
            contentScroll.Content = _manualBodyHost;
            Grid.SetColumn(contentScroll, 1);
            bodyGrid.Children.Add(contentScroll);

            Grid.SetRow(bodyGrid, 1);
            mainGrid.Children.Add(bodyGrid);

            SelectManualChapter(0);

            dialog.Child = mainGrid;
            backdrop.Child = dialog;
            return backdrop;
        }

        private void SelectManualChapter(int idx)
        {
            _activeManualChapterIdx = idx;
            for (int i = 0; i < _manualTocBorders.Count; i++)
            {
                bool active = (i == idx);
                _manualTocBorders[i].Background = active
                    ? Freeze(new SolidColorBrush(Color.FromRgb(0xFE, 0xF2, 0xF2)))
                    : Brushes.Transparent;
                _manualTocBorders[i].BorderBrush = active
                    ? Freeze(new SolidColorBrush(Color.FromRgb(0xFC, 0xA5, 0xA5)))
                    : Brushes.Transparent;
                _manualTocBorders[i].BorderThickness = new Thickness(1);
            }

            if (_manualBodyHost == null) return;
            _manualBodyHost.Children.Clear();

            string heading = "";
            string intro = "";
            string[][] items = null;

            if (idx == 0)
            {
                heading = "第一章 · 三步极速上手（零学习成本安全释放 C 盘）";
                intro = "敏清 SwiftClean 免安装、零后台常驻。双击启动即自动完成本机 C: 盘白名单扫描与 7 重反向安全自检：";
                items = new string[][]
                {
                    new string[] { "第 1 步 · 看绿标确认零误伤", "启动约 7 秒完成扫描后，清单右上角会出现绿色「✓ 已反向核验 X,XXX 个命中项 · 7 重防误删门禁 100% 零误伤通过」。默认勾选的 S+A 级均为浏览器/系统/开发工具纯缓存。" },
                    new string[] { "第 2 步 · 按住或点击「⚡ 一键放心清理」", "默认开启「跨盘后悔舱保护（可撤回）」，可逆项自动移入空间充裕的 D: 盘隔离保护 14 天，常用软件静态组件采用 Win10/11 内核 WOF 无损瘦身（不删任何文件，软件照常秒开）。" },
                    new string[] { "第 3 步 · 发现空间仍不够？去「全盘透视」与「存储扩展」", "左侧第 2 个雷达图标查看哪些未知大文件夹/重复包偷占了 C 盘；左侧第 3 个六边形图标可一键把休眠文件减半、把飞书/微信/大模型无感搬到 D: 盘（原软件完全无感知）。" },
                    new string[] { "想先拿假数据练手？点右上角「演练靶场」", "顶栏右侧可随时切换「实机 C: 盘」与「演练靶场」。演练靶场在隔离沙箱内模拟完整清理、粒子爆炸与后悔归位，100% 不触碰您的真实文件。" }
                };
            }
            else if (idx == 1)
            {
                heading = "第二章 · 顶栏、左侧导航轨与中间 SwiftClean 总览栏";
                intro = "采用黑曜导航轨 + 暖石总览层 + 纯白工作台三层纸感架构，界面任意留白处按住左键均可丝滑拖动窗口：";
                items = new string[][]
                {
                    new string[] { "最左侧黑曜竖栏（6 个图标自上而下）", "上方 4 个主工作台：[1] 共识清理（主界面） · [2] 全盘透视（大目录/查重/7日增长） · [3] 存储扩展（系统巨兽瘦身/无感跨盘搬家） · [4] 后悔归位（一键还原）。下方 3 个工具：[↻] 重新体检 · [i] 软件说明 · [📖] 使用手册。" },
                    new string[] { "顶栏「◀ 铺开纸面 / ▶ 展开总览」与纸脊拖拽", "点击顶栏左上角胶囊，或按住纯白工作台左边缘的浅灰竖条左右拖拽，可将白纸向左铺满全屏沉浸检视长列表，再次点击即弹回三栏视图。" },
                    new string[] { "分级胶囊（全部 / S 必清 / A 秒清 / B 审慎 / L 铁锁）", "S/A 级：100% 纯缓存或可自动重建产物，默认安全勾选；B 级：高收益审慎项（如超 14 天 AI 历史会话缓冲、超 30 天下载安装包），默认绝不勾选，供您按需移入后悔仓；L 铁锁：系统核心、微信记录、设计原稿，物理锁定禁删。" },
                    new string[] { "四象限黑卡与底部彩色涡流「扫描」球", "点击任意一张四象限卡片（系统与浏览器 / 研发与压缩库 / 办公与安装包 / IDE 与冷会话）可单独过滤该领域项目；点击底部彩色粒子球随时重新全盘体检。" }
                };
            }
            else if (idx == 2)
            {
                heading = "第三章 · 共识清理工作台（每个按钮与开关详解）";
                intro = "主工作台只展示经过 BleachBit / Winapp2 / Dism++ / Mole 多源开源白名单交叉验证的安全规则：";
                items = new string[][]
                {
                    new string[] { "「跨盘后悔舱保护（可撤回）」 vs 「直接物理粉碎」", "右上角双模式切换：日常强烈建议保持默认「跨盘后悔舱保护」，文件会写入预写日志（WAL）并移至 D: 盘后悔仓；仅当电脑只有单个 C: 盘或确认无需撤回时再切至「直接物理粉碎」。" },
                    new string[] { "行内「明细」与「目录」按钮", "点击「明细」在行下展开前 18 个最大样本文件，您可取消勾选任意想保留的单个文件（免删白名单）；点击「目录」直接在 Windows 资源管理器中定位该文件夹。" },
                    new string[] { "评分徽章（如 A · 75）怎么算？", "SwiftScore 满分 100 = 空间收益 V(0~40) + 沉睡冷度 C(0~35) + 可逆安全度 R(0~25)，分数越高越值得优先释放。" },
                    new string[] { "「撤回归位」快捷按钮", "位于红色清理主按钮左侧，点击直接跳转至后悔仓时间轴，1 秒将最近一次清理的文件原封不动归还原位。" }
                };
            }
            else if (idx == 3)
            {
                heading = "第四章 · 全盘透视与查重雷达（三大子标签页）";
                intro = "解决「白名单清完了，但 C 盘还是红的，到底谁占了几十 GB？」的终极追凶视图：";
                items = new string[][]
                {
                    new string[] { "子页 1 · 全盘大目录", "极速扫描全盘前 28 个体积最大的文件夹。凡不在常规清理白名单内的自建目录会醒目标注「名单外盲区」，点击右侧「打开核查」直达目录。" },
                    new string[] { "子页 2 · 巨型与查重（智能区分可移备份 vs 运行组件）", "自动置顶可安全移入 D: 盘后悔仓的独立安装包/归档包/旧录屏（橙色「可移走备份」）；对 hiberfil.sys 等内核巨兽提供「去释放 →」一键跳转；对飞书/VS Code 等软件各自的同名运行组件（如 icudtl.dat）自动上锁只读保护，绝不误删破坏软件。" },
                    new string[] { "子页 3 · 7日增长（空间暴涨追凶榜）", "与历史体积基线自动差分，揪出最近 7 天偷偷膨胀最猛的前 20 个幕后目录及头号新增大文件。" }
                };
            }
            else if (idx == 4)
            {
                heading = "第五章 · 存储扩展实验室（不删文件也能腾出几十 GB）";
                intro = "针对不能直接硬删的系统级巨兽与臃肿桌面软件，提供事务级无损瘦身与跨盘无感搬家：";
                items = new string[][]
                {
                    new string[] { "休眠文件 (hiberfil.sys) 三态调优", "台式机或不常用休眠的笔记本可点「精简为 40%（保留快速启动）」立省数 GB 内存镜像空间，或一键彻底关闭/随时恢复默认。" },
                    new string[] { "虚拟内存 (pagefile.sys) 跨盘接管 & WSL2/Docker 虚拟盘压实", "双盘电脑可一键将 C: 盘数 GB 分页文件迁往 D: 盘托管（重启生效，支持一键恢复自动管理）；对膨胀的 ext4.vhdx 执行离线紧凑压实。" },
                    new string[] { "桌面软件 / AI 模型库「无感跨盘软链搬家」", "支持飞书、钉钉、微信文件目录、Ollama/HuggingFace 模型库及任意自选大目录迁往 D: 盘：先完整校验克隆 + 保留旧备份，再在 C: 盘原位建立 NTFS 目录联接（Junction）。若飞书正在运行，点击「一键退飞书并搬 D 盘」会自动温和关闭后搬迁；搬完软件照常打开完全无感，且随时支持「无损迁回 C: 盘」。" },
                    new string[] { "系统「下载 / 视频 / 文档」库官方 API 迁居与无损扩卷", "调用 Windows SHSetKnownFolderPath 官方接口将高频膨胀系统库迁至 D: 盘；自动探测 C: 盘右侧是否存在紧邻未分配空间以供在线并入。" }
                };
            }
            else
            {
                heading = "第六章 · 后悔归位中心与 7 重防误删安全铁锁";
                intro = "哪怕点错也不怕 —— 行业独创预写日志（WAL）断电自愈后悔仓与每次扫描自动反向取证门禁：";
                items = new string[][]
                {
                    new string[] { "批次时间轴与「一键原路归位」", "所有经后悔仓隔离的文件按批次记录原始路径、大小与到期倒计时（默认守护 14 天）。点击「原路归位」自动还原文件与原始修改时间；若原位置后来新建了同名更新文件，旧文件会自动附加「(后悔仓归位)」后缀并存，绝不覆盖您的新工作成果！" },
                    new string[] { "到期释放提醒与「彻底删除释放」", "超过 14 天确认软件与工作一切正常后，可点击单批次「彻底释放」或顶栏「一键清空到期批次」，真正腾出 D: 盘空间；亦可通过「更改后悔仓盘符」指定任意本地 NTFS 大盘。" },
                    new string[] { "每次扫描自动执行的 7 重反向自检门禁", "引擎对每次命中结果自动反向核验：[1] L0 系统引导/聊天库/设计原稿零混入 · [2] 24h 内热临时块与 14 天内 .NET 单文件运行库零混入 · [3] .lock/.pid 进程锁哨兵零触碰 · [4] NTFS $I30 实时时间戳防伪 · [5] WOF 已压文件零复扫虚标 · [6] MFT 硬链接饱和度精算 · [7] AppData 运行组件查重铁锁保护。" }
                };
            }

            _manualBodyHost.Children.Add(new TextBlock
            {
                Text = heading,
                FontSize = 15.0,
                FontWeight = FontWeights.Bold,
                Foreground = Freeze(new SolidColorBrush(Color.FromRgb(0x16, 0x18, 0x1D))),
                Margin = new Thickness(0, 0, 0, 6)
            });
            _manualBodyHost.Children.Add(new TextBlock
            {
                Text = intro,
                FontSize = 12.0,
                Foreground = Freeze(new SolidColorBrush(Color.FromRgb(0x52, 0x52, 0x5B))),
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 14)
            });

            for (int k = 0; k < items.Length; k++)
            {
                Border card = new Border
                {
                    CornerRadius = new CornerRadius(11),
                    Background = Freeze(new SolidColorBrush(Color.FromRgb(0xF9, 0xFA, 0xFB))),
                    BorderBrush = Freeze(new SolidColorBrush(Color.FromRgb(0xEC, 0xEE, 0xF2))),
                    BorderThickness = new Thickness(1),
                    Padding = new Thickness(14, 11, 14, 11),
                    Margin = new Thickness(0, 0, 0, 10)
                };
                StackPanel csp = new StackPanel();
                csp.Children.Add(new TextBlock
                {
                    Text = items[k][0],
                    FontSize = 12.6,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = Freeze(new SolidColorBrush(Color.FromRgb(0x18, 0x18, 0x1B)))
                });
                csp.Children.Add(new TextBlock
                {
                    Text = items[k][1],
                    FontSize = 11.6,
                    Foreground = Freeze(new SolidColorBrush(Color.FromRgb(0x4B, 0x55, 0x63))),
                    TextWrapping = TextWrapping.Wrap,
                    LineHeight = 18.0,
                    Margin = new Thickness(0, 4, 0, 0)
                });
                card.Child = csp;
                _manualBodyHost.Children.Add(card);
            }

            Border bottomLink = new Border
            {
                CornerRadius = new CornerRadius(9),
                Background = Freeze(new SolidColorBrush(Color.FromRgb(0xFE, 0xF2, 0xF2))),
                BorderBrush = Freeze(new SolidColorBrush(Color.FromRgb(0xFE, 0xCA, 0xCA))),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(14, 9, 14, 9),
                Margin = new Thickness(0, 4, 0, 0),
                Cursor = Cursors.Hand,
                Child = new TextBlock
                {
                    Text = "💡 想边看界面标注图与 GIF 动态操作演示边对照？点击此处在浏览器打开《敏清 SwiftClean 高清图文使用手册》对应章节 ↗",
                    FontSize = 11.5,
                    FontWeight = FontWeights.Medium,
                    Foreground = BrCrimson,
                    TextWrapping = TextWrapping.Wrap
                }
            };
            int targetCh = idx + 1;
            bottomLink.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                OpenExternalHtmlManual("ch" + targetCh);
            };
            _manualBodyHost.Children.Add(bottomLink);
        }

        private static UIElement MakeAboutInfoIcon(Color strokeColor)
        {
            Canvas c = new Canvas { Width = 18, Height = 18, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            Brush br = Freeze(new SolidColorBrush(strokeColor));
            c.Children.Add(new Path
            {
                Data = Geometry.Parse("M 9,2.2 A 6.8,6.8 0 1 0 9,15.8 A 6.8,6.8 0 1 0 9,2.2 Z M 9,8.3 V 12.6"),
                Stroke = br,
                StrokeThickness = 1.55,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round
            });
            Border dot = new Border
            {
                Width = 2.2,
                Height = 2.2,
                CornerRadius = new CornerRadius(1.1),
                Background = br
            };
            Canvas.SetLeft(dot, 7.9);
            Canvas.SetTop(dot, 5.1);
            c.Children.Add(dot);
            return c;
        }

        private void ShowAboutModal(bool visible)
        {
            if (_aboutModalOverlay != null)
            {
                _aboutModalOverlay.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
            }
            if (_btnAboutRail != null)
            {
                _btnAboutRail.Background = visible
                    ? new SolidColorBrush(Color.FromRgb(0x28, 0x28, 0x32))
                    : Brushes.Transparent;
                _btnAboutRail.Child = MakeAboutInfoIcon(visible ? Colors.White : Color.FromRgb(0xB4, 0xB4, 0xBE));
            }
        }

        private void StartBackgroundUpdateProbeAsync(bool manualTriggered, Action<bool> onDone = null)
        {
            if (!manualTriggered && !AutoUpdater.IsAutoCheckEnabled())
            {
                if (onDone != null) onDone(false);
                return;
            }

            Task.Run(delegate
            {
                if (!manualTriggered)
                    System.Threading.Thread.Sleep(1600);

                UpdateManifestInfo found = AutoUpdater.CheckForUpdate(null, manualTriggered ? 4500 : 2800);
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (found != null)
                    {
                        _pendingUpdateInfo = found;
                        if (_btnTopUpdatePill != null && _txtTopUpdatePill != null)
                        {
                            _txtTopUpdatePill.Text = "↑ 发现 v" + found.LatestVersion + " · 点击 1 秒升级";
                            _btnTopUpdatePill.Visibility = Visibility.Visible;
                        }
                        if (onDone != null) onDone(true);
                        if (manualTriggered)
                            PromptAndExecuteSelfUpdate(found);
                    }
                    else
                    {
                        if (onDone != null) onDone(false);
                        if (manualTriggered)
                        {
                            MessageBox.Show(
                                this,
                                "当前运行的敏清 SwiftClean v" + AutoUpdater.CurrentAppVersion + " 已是最新发布版本（或当前处于离线状态）。",
                                "敏清 SwiftClean · 版本检查",
                                MessageBoxButton.OK,
                                MessageBoxImage.Information);
                        }
                    }
                }));
            });
        }

        private void PromptAndExecuteSelfUpdate(UpdateManifestInfo info)
        {
            if (info == null || _isUpdatingSelf) return;

            System.Text.StringBuilder notes = new System.Text.StringBuilder();
            notes.AppendFormat("检测到敏清 SwiftClean 新版本：v{0}（当前版本 v{1}）\r\n", info.LatestVersion, AutoUpdater.CurrentAppVersion);
            if (!string.IsNullOrEmpty(info.PublishedAt))
                notes.AppendFormat("发布日期：{0}\r\n", info.PublishedAt);
            if (info.Changelog != null && info.Changelog.Count > 0)
            {
                notes.AppendLine("\r\n【本次更新内容】");
                for (int i = 0; i < info.Changelog.Count; i++)
                    notes.AppendLine("  · " + info.Changelog[i]);
            }
            notes.AppendLine("\r\n是否立即下载并通过 RSA-2048 验签执行「1 秒单文件免装热升级」？");
            notes.AppendLine("（点击「是」自动升级并重启；点击「否」打开产品官网查看详情；点击「取消」稍后再说）");

            MessageBoxResult choice = MessageBox.Show(
                this,
                notes.ToString(),
                "敏清 SwiftClean · 发现新版本 v" + info.LatestVersion,
                MessageBoxButton.YesNoCancel,
                MessageBoxImage.Information);

            if (choice == MessageBoxResult.No)
            {
                try { Process.Start(!string.IsNullOrEmpty(info.WebUrl) ? info.WebUrl : AutoUpdater.ProductAnchorUrl); } catch { }
                return;
            }
            if (choice != MessageBoxResult.Yes)
                return;

            _isUpdatingSelf = true;
            if (_txtTopUpdatePill != null)
                _txtTopUpdatePill.Text = "正在安全下载校验 v" + info.LatestVersion + " ...";

            string currentExePath = System.Reflection.Assembly.GetExecutingAssembly().Location;
            Task.Run(delegate
            {
                string err;
                bool ok = AutoUpdater.DownloadVerifyAndStageUpdate(info, currentExePath, true, out err);
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    _isUpdatingSelf = false;
                    if (!ok)
                    {
                        if (_txtTopUpdatePill != null)
                            _txtTopUpdatePill.Text = "↑ 发现 v" + info.LatestVersion + " · 点击重试";
                        MessageBoxResult openWeb = MessageBox.Show(
                            this,
                            err + "\r\n\r\n是否立即在浏览器打开产品矩阵官网手动获取最新版？",
                            "敏清 SwiftClean · 在线热升级提示",
                            MessageBoxButton.YesNo,
                            MessageBoxImage.Warning);
                        if (openWeb == MessageBoxResult.Yes)
                        {
                            try { Process.Start(!string.IsNullOrEmpty(info.WebUrl) ? info.WebUrl : AutoUpdater.ProductAnchorUrl); } catch { }
                        }
                        return;
                    }

                    // 升级包已通过 RSA-2048 + SHA-256 核验并就位：先释放单实例互斥锁，再拉起新版进程并退出当前窗口
                    Program.ReleaseSingleInstanceMutex();
                    try
                    {
                        Process.Start(new ProcessStartInfo
                        {
                            FileName = currentExePath,
                            WorkingDirectory = System.IO.Path.GetDirectoryName(currentExePath) ?? "",
                            UseShellExecute = true
                        });
                    }
                    catch { }
                    Close();
                }));
            });
        }

        private Border BuildAboutModalOverlay()
        {
            Border backdrop = new Border
            {
                CornerRadius = new CornerRadius(24),
                Background = Freeze(new SolidColorBrush(Color.FromArgb(0x78, 0x0C, 0x0C, 0x10))),
                Visibility = Visibility.Collapsed
            };
            backdrop.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                if (ReferenceEquals(e.OriginalSource, backdrop))
                {
                    e.Handled = true;
                    ShowAboutModal(false);
                }
            };

            Border dialog = new Border
            {
                Width = 760,
                Height = 560,
                CornerRadius = new CornerRadius(18),
                Background = Brushes.White,
                BorderBrush = Freeze(new SolidColorBrush(Color.FromRgb(0xE4, 0xE4, 0xEA))),
                BorderThickness = new Thickness(1),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            dialog.Effect = new DropShadowEffect
            {
                BlurRadius = 36,
                ShadowDepth = 12,
                Direction = 270,
                Color = Colors.Black,
                Opacity = 0.26
            };
            dialog.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                if (e.ChangedButton == MouseButton.Left && e.ClickCount == 1 &&
                    !IsInteractiveElementHit(e.OriginalSource as DependencyObject, dialog))
                {
                    BeginSmoothWindowDrag();
                }
            };

            Grid dialogGrid = new Grid();
            dialogGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(56) });
            dialogGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            // 1. 顶部标题栏：软件说明 + 右上角关闭按钮
            Border headerBar = new Border
            {
                BorderBrush = Freeze(new SolidColorBrush(Color.FromRgb(0xEE, 0xF0, 0xF4))),
                BorderThickness = new Thickness(0, 0, 0, 1),
                Padding = new Thickness(24, 0, 18, 0)
            };
            Grid headerGrid = new Grid();
            headerGrid.Children.Add(new TextBlock
            {
                Text = "软件说明",
                FontSize = 16.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = Freeze(new SolidColorBrush(Color.FromRgb(0x16, 0x18, 0x1D))),
                VerticalAlignment = VerticalAlignment.Center
            });

            Border btnClose = new Border
            {
                Width = 34,
                Height = 34,
                CornerRadius = new CornerRadius(10),
                Background = Freeze(new SolidColorBrush(Color.FromRgb(0xF5, 0xF6, 0xF8))),
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center,
                Cursor = Cursors.Hand,
                Child = MakeStrokeIcon("M 5.5,5.5 L 12.5,12.5 M 12.5,5.5 L 5.5,12.5", Color.FromRgb(0x3F, 0x3F, 0x46))
            };
            btnClose.MouseEnter += delegate
            {
                btnClose.Background = Freeze(new SolidColorBrush(Color.FromRgb(0xFE, 0xE2, 0xE2)));
                btnClose.Child = MakeStrokeIcon("M 5.5,5.5 L 12.5,12.5 M 12.5,5.5 L 5.5,12.5", Color.FromRgb(0xDC, 0x26, 0x26));
            };
            btnClose.MouseLeave += delegate
            {
                btnClose.Background = Freeze(new SolidColorBrush(Color.FromRgb(0xF5, 0xF6, 0xF8)));
                btnClose.Child = MakeStrokeIcon("M 5.5,5.5 L 12.5,12.5 M 12.5,5.5 L 5.5,12.5", Color.FromRgb(0x3F, 0x3F, 0x46));
            };
            btnClose.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                ShowAboutModal(false);
            };
            headerGrid.Children.Add(btnClose);
            headerBar.Child = headerGrid;
            Grid.SetRow(headerBar, 0);
            dialogGrid.Children.Add(headerBar);

            // 2. 主体双栏：左侧（品牌 + 开发者信息 + 历史版本简写表格） + 右侧（微信赞赏码卡片）
            Grid bodyGrid = new Grid { Margin = new Thickness(24, 18, 24, 20) };
            bodyGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            bodyGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(228) });

            Grid leftCol = new Grid { Margin = new Thickness(0, 0, 20, 0) };
            leftCol.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            leftCol.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            leftCol.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            leftCol.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            leftCol.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            // 品牌徽标与克制优雅的版本副题（去除生硬工程红标，改用温润内敛字序）
            StackPanel brandRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 12) };
            Border logoBox = new Border
            {
                Width = 52,
                Height = 52,
                CornerRadius = new CornerRadius(14),
                Background = Freeze(new SolidColorBrush(Color.FromRgb(0x14, 0x15, 0x1C))),
                Margin = new Thickness(0, 0, 14, 0)
            };
            Image aboutLogo = new Image
            {
                Width = 36,
                Height = 36,
                Stretch = Stretch.Uniform,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Source = LoadEmbeddedBrandLogo(false)
            };
            RenderOptions.SetBitmapScalingMode(aboutLogo, BitmapScalingMode.HighQuality);
            logoBox.Child = aboutLogo;
            brandRow.Children.Add(logoBox);

            StackPanel brandMeta = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            brandMeta.Children.Add(new TextBlock
            {
                Text = "敏清 SwiftClean",
                FontSize = 18.0,
                FontWeight = FontWeights.Bold,
                Foreground = Freeze(new SolidColorBrush(Color.FromRgb(0x16, 0x18, 0x1D)))
            });
            StackPanel verLine = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 0) };
            verLine.Children.Add(new TextBlock
            {
                Text = "8.5.0",
                FontSize = 12.2,
                FontWeight = FontWeights.SemiBold,
                Foreground = Freeze(new SolidColorBrush(Color.FromRgb(0x3F, 0x3F, 0x46))),
                VerticalAlignment = VerticalAlignment.Center
            });
            verLine.Children.Add(new TextBlock
            {
                Text = "  ·  极快 · 极准 · 极全 · 极轻 · 零残留",
                FontSize = 12.0,
                FontWeight = FontWeights.Medium,
                Foreground = Freeze(new SolidColorBrush(Color.FromRgb(0x52, 0x52, 0x5B))),
                VerticalAlignment = VerticalAlignment.Center
            });
            brandMeta.Children.Add(verLine);
            brandRow.Children.Add(brandMeta);
            Grid.SetRow(brandRow, 0);
            leftCol.Children.Add(brandRow);

            // 产品造物信条栏（温润纸感底衬 + 细墨竖线：极度轻量、不驻留内存、疾速、稳妥、永久免费）
            Border creedCard = new Border
            {
                CornerRadius = new CornerRadius(0, 8, 8, 0),
                Background = Freeze(new SolidColorBrush(Color.FromRgb(0xF8, 0xF7, 0xF5))),
                BorderBrush = Freeze(new SolidColorBrush(Color.FromRgb(0x27, 0x27, 0x2A))),
                BorderThickness = new Thickness(2.5, 0, 0, 0),
                Padding = new Thickness(12, 8.5, 12, 8.5),
                Margin = new Thickness(0, 0, 0, 12)
            };
            StackPanel creedStack = new StackPanel();
            creedStack.Children.Add(new TextBlock
            {
                Text = "只留清爽，不留打扰 —— 关窗即彻底退出，从不常驻后台占用一丝内存。",
                FontSize = 11.7,
                FontWeight = FontWeights.Medium,
                Foreground = Freeze(new SolidColorBrush(Color.FromRgb(0x1F, 0x21, 0x26))),
                TextWrapping = TextWrapping.Wrap
            });
            creedStack.Children.Add(new TextBlock
            {
                Text = "不足 1MB 免装即启  ·  9 重反向门禁零误伤  ·  跨盘后悔仓可撤回  ·  无广告永久免费",
                FontSize = 10.8,
                Foreground = Freeze(new SolidColorBrush(Color.FromRgb(0x66, 0x6A, 0x73))),
                Margin = new Thickness(0, 3.5, 0, 0),
                TextWrapping = TextWrapping.Wrap
            });
            creedCard.Child = creedStack;
            Grid.SetRow(creedCard, 1);
            leftCol.Children.Add(creedCard);

            // 开发者与联系方式行（对齐 Inklet 墨点样式）
            Grid authorGrid = new Grid { Margin = new Thickness(0, 0, 0, 10) };
            authorGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(98) });
            authorGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            authorGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(25) });
            authorGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(26) });
            authorGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(26) });
            authorGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(28) });

            TextBlock lblAuthor = new TextBlock
            {
                Text = "软件编写作者",
                FontSize = 12.3,
                Foreground = Freeze(new SolidColorBrush(Color.FromRgb(0x68, 0x6D, 0x76))),
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetRow(lblAuthor, 0);
            Grid.SetColumn(lblAuthor, 0);
            authorGrid.Children.Add(lblAuthor);

            TextBlock valAuthor = new TextBlock
            {
                Text = "达芬奇Vincent",
                FontSize = 12.5,
                FontWeight = FontWeights.Medium,
                Foreground = Freeze(new SolidColorBrush(Color.FromRgb(0x1E, 0x20, 0x26))),
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetRow(valAuthor, 0);
            Grid.SetColumn(valAuthor, 1);
            authorGrid.Children.Add(valAuthor);

            TextBlock lblContact = new TextBlock
            {
                Text = "联系方式",
                FontSize = 12.3,
                Foreground = Freeze(new SolidColorBrush(Color.FromRgb(0x68, 0x6D, 0x76))),
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetRow(lblContact, 1);
            Grid.SetColumn(lblContact, 0);
            authorGrid.Children.Add(lblContact);

            StackPanel contactValWrap = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            contactValWrap.Children.Add(new TextBlock
            {
                Text = "微信号 seveniear_7",
                FontSize = 12.5,
                FontWeight = FontWeights.Medium,
                Foreground = Freeze(new SolidColorBrush(Color.FromRgb(0x1E, 0x20, 0x26))),
                VerticalAlignment = VerticalAlignment.Center
            });
            TextBlock txtCopyWx = new TextBlock
            {
                Text = "复制",
                FontSize = 10.2,
                FontWeight = FontWeights.Medium,
                Foreground = Freeze(new SolidColorBrush(Color.FromRgb(0x52, 0x52, 0x5B)))
            };
            Border btnCopyWx = new Border
            {
                CornerRadius = new CornerRadius(5),
                Background = Freeze(new SolidColorBrush(Color.FromRgb(0xF4, 0xF4, 0xF6))),
                BorderBrush = Freeze(new SolidColorBrush(Color.FromRgb(0xE4, 0xE4, 0xE7))),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(7, 1.5, 7, 1.5),
                Margin = new Thickness(8, 0, 0, 0),
                Cursor = Cursors.Hand,
                VerticalAlignment = VerticalAlignment.Center,
                Child = txtCopyWx
            };
            btnCopyWx.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                try
                {
                    Clipboard.SetText("seveniear_7");
                    txtCopyWx.Text = "已复制 ✓";
                    txtCopyWx.Foreground = BrCrimson;
                }
                catch { }
            };
            contactValWrap.Children.Add(btnCopyWx);
            Grid.SetRow(contactValWrap, 1);
            Grid.SetColumn(contactValWrap, 1);
            authorGrid.Children.Add(contactValWrap);

            TextBlock lblSite = new TextBlock
            {
                Text = "产品矩阵官网",
                FontSize = 12.3,
                Foreground = Freeze(new SolidColorBrush(Color.FromRgb(0x68, 0x6D, 0x76))),
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetRow(lblSite, 2);
            Grid.SetColumn(lblSite, 0);
            authorGrid.Children.Add(lblSite);

            StackPanel siteWrap = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            siteWrap.Children.Add(new TextBlock
            {
                Text = "qingyumin.github.io",
                FontSize = 12.2,
                FontWeight = FontWeights.Medium,
                Foreground = Freeze(new SolidColorBrush(Color.FromRgb(0x1E, 0x20, 0x26))),
                VerticalAlignment = VerticalAlignment.Center
            });
            Border btnOpenSite = new Border
            {
                CornerRadius = new CornerRadius(5),
                Background = Freeze(new SolidColorBrush(Color.FromRgb(0xF4, 0xF4, 0xF6))),
                BorderBrush = Freeze(new SolidColorBrush(Color.FromRgb(0xE4, 0xE4, 0xE7))),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(7, 1.5, 7, 1.5),
                Margin = new Thickness(8, 0, 0, 0),
                Cursor = Cursors.Hand,
                VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock
                {
                    Text = "打开官网 ↗",
                    FontSize = 10.2,
                    FontWeight = FontWeights.Medium,
                    Foreground = Freeze(new SolidColorBrush(Color.FromRgb(0x3F, 0x3F, 0x46)))
                }
            };
            btnOpenSite.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                try { Process.Start(AutoUpdater.StudioPortalUrl); } catch { }
            };
            siteWrap.Children.Add(btnOpenSite);
            Grid.SetRow(siteWrap, 2);
            Grid.SetColumn(siteWrap, 1);
            authorGrid.Children.Add(siteWrap);

            TextBlock lblUpd = new TextBlock
            {
                Text = "自动版本提示",
                FontSize = 12.3,
                Foreground = Freeze(new SolidColorBrush(Color.FromRgb(0x68, 0x6D, 0x76))),
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetRow(lblUpd, 3);
            Grid.SetColumn(lblUpd, 0);
            authorGrid.Children.Add(lblUpd);

            StackPanel updWrap = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            CheckBox chkAutoUpd = new CheckBox
            {
                Content = "联网自动提示更新",
                IsChecked = AutoUpdater.IsAutoCheckEnabled(),
                FontSize = 11.6,
                Foreground = Freeze(new SolidColorBrush(Color.FromRgb(0x3F, 0x3F, 0x46))),
                VerticalAlignment = VerticalAlignment.Center
            };
            chkAutoUpd.Checked += delegate { AutoUpdater.SetAutoCheckEnabled(true); };
            chkAutoUpd.Unchecked += delegate { AutoUpdater.SetAutoCheckEnabled(false); };
            updWrap.Children.Add(chkAutoUpd);

            TextBlock txtCheckNow = new TextBlock
            {
                Text = "检查新版",
                FontSize = 10.2,
                FontWeight = FontWeights.Medium,
                Foreground = BrCrimson
            };
            Border btnCheckNow = new Border
            {
                CornerRadius = new CornerRadius(5),
                Background = BrCrimsonSoft,
                BorderBrush = Freeze(new SolidColorBrush(Color.FromRgb(0xFD, 0xCD, 0xD3))),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(7, 1.5, 7, 1.5),
                Margin = new Thickness(8, 0, 0, 0),
                Cursor = Cursors.Hand,
                VerticalAlignment = VerticalAlignment.Center,
                Child = txtCheckNow
            };
            btnCheckNow.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                txtCheckNow.Text = "正在查询...";
                StartBackgroundUpdateProbeAsync(true, delegate(bool found)
                {
                    txtCheckNow.Text = found ? "发现新版 !" : "已是最新 ✓";
                });
            };
            updWrap.Children.Add(btnCheckNow);
            Grid.SetRow(updWrap, 3);
            Grid.SetColumn(updWrap, 1);
            authorGrid.Children.Add(updWrap);

            Grid.SetRow(authorGrid, 2);
            leftCol.Children.Add(authorGrid);

            // 分割线 + 版本更新标题
            StackPanel verHeaderWrap = new StackPanel { Margin = new Thickness(0, 0, 0, 8) };
            verHeaderWrap.Children.Add(new Border
            {
                Height = 1,
                Background = Freeze(new SolidColorBrush(Color.FromRgb(0xEE, 0xF0, 0xF4))),
                Margin = new Thickness(0, 0, 0, 10)
            });
            verHeaderWrap.Children.Add(new TextBlock
            {
                Text = "版本更新",
                FontSize = 13.0,
                FontWeight = FontWeights.SemiBold,
                Foreground = Freeze(new SolidColorBrush(Color.FromRgb(0x18, 0x1A, 0x20)))
            });
            Grid.SetRow(verHeaderWrap, 3);
            leftCol.Children.Add(verHeaderWrap);

            // 版本更新表格（无横向滚动条，多行自适应换行）
            Border tableCard = new Border
            {
                CornerRadius = new CornerRadius(10),
                BorderBrush = Freeze(new SolidColorBrush(Color.FromRgb(0xEA, 0xEC, 0xF0))),
                BorderThickness = new Thickness(1),
                Background = Brushes.White
            };
            Grid tableGrid = new Grid();
            tableGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(32) });
            tableGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            Border thBorder = new Border
            {
                CornerRadius = new CornerRadius(9, 9, 0, 0),
                Background = Freeze(new SolidColorBrush(Color.FromRgb(0xF8, 0xFA, 0xFC))),
                BorderBrush = Freeze(new SolidColorBrush(Color.FromRgb(0xEA, 0xEC, 0xF0))),
                BorderThickness = new Thickness(0, 0, 0, 1),
                Padding = new Thickness(12, 0, 12, 0)
            };
            Grid thCols = new Grid();
            thCols.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(58) });
            thCols.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            thCols.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(82) });
            TextBlock thVer = new TextBlock { Text = "版本", FontSize = 11.4, FontWeight = FontWeights.SemiBold, Foreground = Freeze(new SolidColorBrush(Color.FromRgb(0x33, 0x41, 0x55))), VerticalAlignment = VerticalAlignment.Center };
            TextBlock thDesc = new TextBlock { Text = "更新内容", FontSize = 11.4, FontWeight = FontWeights.SemiBold, Foreground = Freeze(new SolidColorBrush(Color.FromRgb(0x33, 0x41, 0x55))), VerticalAlignment = VerticalAlignment.Center };
            TextBlock thDate = new TextBlock { Text = "日期", FontSize = 11.4, FontWeight = FontWeights.SemiBold, Foreground = Freeze(new SolidColorBrush(Color.FromRgb(0x33, 0x41, 0x55))), VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Right };
            Grid.SetColumn(thVer, 0);
            Grid.SetColumn(thDesc, 1);
            Grid.SetColumn(thDate, 2);
            thCols.Children.Add(thVer);
            thCols.Children.Add(thDesc);
            thCols.Children.Add(thDate);
            thBorder.Child = thCols;
            Grid.SetRow(thBorder, 0);
            tableGrid.Children.Add(thBorder);

            ScrollViewer verScroll = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Focusable = false,
                Background = Brushes.Transparent
            };
            StackPanel verRows = new StackPanel();
            string[][] logs = new string[][]
            {
                new string[] { "8.5.0", "上线多源免代理联网版本探针、RSA-2048 签名验真、顶栏提示胶囊与单文件 1 秒无黑框自替换升级", "2026-11-29" },
                new string[] { "8.4.0", "ToC 发行加固：单 C 盘防假清理自适应、后台零冻结释放引擎、单实例防重入锁与高分屏长路径清单", "2026-11-29" },
                new string[] { "8.3.0", "上线内嵌 Chromium 多分区纯缓存引擎、AI 改码冷快照与编辑时间轴治理及 9 重反向门禁", "2026-11-28" },
                new string[] { "8.2.0", "上线 SQLite 空闲页无损紧缩、双层分片窃取加速、正交字典树去重与孤儿残留雷达", "2026-11-28" },
                new string[] { "8.1.0", "焕新「极快·极准·极全·极轻·零残留」信条、MFT硬链接饱和精算与图文使用手册", "2026-11-28" },
                new string[] { "8.0.0", "全并发秒级引擎、7重反向防误删自检门禁、NTFS硬链接去重与热会话保护", "2026-11-28" },
                new string[] { "7.9.0", "后悔仓断电自愈日志、单遍秒级引擎、目标盘已有库无损合并与沉浸工作台自动折叠", "2026-11-28" },
                new string[] { "7.8.0", "清爽零遮挡交互（仅点前方描述显详情，挪开即隐）与一键退飞书直搬 D 盘", "2026-11-28" },
                new string[] { "7.7.0", "焕新白话「能不能删·怎么删」指引、零黑框按压进度按钮与 AI 模型库治理", "2026-11-28" },
                new string[] { "7.6.0", "上线全盘未知大目录极速透视镜与休眠/分页/VHDX三大系统巨兽无损调优", "2026-11-27" },
                new string[] { "7.5.0", "支持全界面空白处随意拖动，升级 DWM 硬件级丝滑跟手窗口引擎", "2026-11-27" },
                new string[] { "7.4.0", "润色产品理念与说明页排版：用完即走、零驻留、永久免费", "2026-11-27" },
                new string[] { "7.3.0", "新增左侧软件说明面板，收录版本简志、作者信息与赞赏码", "2026-11-27" },
                new string[] { "7.2.0", "上线底部彩色粒子涡流扫描球，规范存储扩展与扩卷指引", "2026-11-27" },
                new string[] { "7.0.0", "支持分区拓扑透视、系统文件夹跨盘迁居与 WSL2 卷迁移", "2026-11-26" },
                new string[] { "6.5.0", "打磨高分屏字体呼吸感，新增旧版驱动与系统组件空间回收", "2026-11-25" },
                new string[] { "6.0.0", "上线近 7 日空间增长追踪、残留补丁清理与冷媒体归档", "2026-11-24" },
                new string[] { "5.0.0", "焕新黑·暖石·纯白三层纸感界面与空间释放粒子动效", "2026-11-22" },
                new string[] { "4.0.0", "加入重复文件雷达、无感目录联接搬家与跨盘后悔仓", "2026-11-20" },
                new string[] { "1.0.0", "确立白名单安全边界与系统引导保护，首发单文件免装版", "2026-11-18" }
            };
            for (int i = 0; i < logs.Length; i++)
            {
                bool isLatest = (i == 0);
                Border rBorder = new Border
                {
                    BorderBrush = Freeze(new SolidColorBrush(Color.FromRgb(0xF1, 0xF3, 0xF6))),
                    BorderThickness = new Thickness(0, 0, 0, i == logs.Length - 1 ? 0 : 1),
                    Padding = new Thickness(12, 8.5, 12, 8.5)
                };
                Grid rGrid = new Grid();
                rGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(58) });
                rGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                rGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(82) });

                TextBlock cVer = new TextBlock
                {
                    Text = logs[i][0],
                    FontSize = 11.5,
                    FontWeight = isLatest ? FontWeights.SemiBold : FontWeights.Normal,
                    Foreground = isLatest ? Freeze(new SolidColorBrush(Color.FromRgb(0x25, 0x4E, 0x70))) : Freeze(new SolidColorBrush(Color.FromRgb(0x64, 0x74, 0x8B))),
                    VerticalAlignment = VerticalAlignment.Top,
                    Margin = new Thickness(0, 1, 0, 0)
                };
                TextBlock cDesc = new TextBlock
                {
                    Text = logs[i][1],
                    FontSize = 11.6,
                    Foreground = Freeze(new SolidColorBrush(Color.FromRgb(0x27, 0x2B, 0x33))),
                    TextWrapping = TextWrapping.Wrap,
                    LineHeight = 17.5,
                    Margin = new Thickness(0, 0, 8, 0)
                };
                TextBlock cDate = new TextBlock
                {
                    Text = logs[i][2],
                    FontSize = 11.2,
                    Foreground = Freeze(new SolidColorBrush(Color.FromRgb(0x8A, 0x94, 0xA6))),
                    HorizontalAlignment = HorizontalAlignment.Right,
                    VerticalAlignment = VerticalAlignment.Top,
                    Margin = new Thickness(0, 1, 0, 0)
                };
                Grid.SetColumn(cVer, 0);
                Grid.SetColumn(cDesc, 1);
                Grid.SetColumn(cDate, 2);
                rGrid.Children.Add(cVer);
                rGrid.Children.Add(cDesc);
                rGrid.Children.Add(cDate);
                rBorder.Child = rGrid;
                verRows.Children.Add(rBorder);
            }
            verScroll.Content = verRows;
            Grid.SetRow(verScroll, 1);
            tableGrid.Children.Add(verScroll);
            tableCard.Child = tableGrid;
            Grid.SetRow(tableCard, 4);
            leftCol.Children.Add(tableCard);

            Grid.SetColumn(leftCol, 0);
            bodyGrid.Children.Add(leftCol);

            // 右侧栏：微信赞赏码卡片
            Border donateCard = new Border
            {
                CornerRadius = new CornerRadius(14),
                Background = Freeze(new SolidColorBrush(Color.FromRgb(0xFA, 0xFA, 0xFC))),
                BorderBrush = Freeze(new SolidColorBrush(Color.FromRgb(0xEA, 0xEC, 0xF0))),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(16, 18, 16, 16)
            };
            StackPanel donateStack = new StackPanel
            {
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center
            };
            donateStack.Children.Add(new TextBlock
            {
                Text = "赞赏支持",
                FontSize = 13.0,
                FontWeight = FontWeights.SemiBold,
                Foreground = Freeze(new SolidColorBrush(Color.FromRgb(0x27, 0x27, 0x2A))),
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 0, 0, 12)
            });

            Border qrFrame = new Border
            {
                Width = 186,
                Height = 186,
                CornerRadius = new CornerRadius(14),
                Background = Brushes.White,
                BorderBrush = Freeze(new SolidColorBrush(Color.FromRgb(0xED, 0xEE, 0xF2))),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(6),
                HorizontalAlignment = HorizontalAlignment.Center
            };
            BitmapSource donateQrBmp = LoadEmbeddedPngResource("SwiftClean.DonateQr.png");
            if (donateQrBmp != null)
            {
                Image qrImg = new Image
                {
                    Stretch = Stretch.Uniform,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                    Source = donateQrBmp
                };
                RenderOptions.SetBitmapScalingMode(qrImg, BitmapScalingMode.HighQuality);
                qrFrame.Child = qrImg;
            }
            donateStack.Children.Add(qrFrame);

            donateStack.Children.Add(new TextBlock
            {
                Text = "“您的赞赏是我前进的动力，谢谢！”",
                FontSize = 11.4,
                FontWeight = FontWeights.Medium,
                Foreground = Freeze(new SolidColorBrush(Color.FromRgb(0x1F, 0x23, 0x29))),
                TextWrapping = TextWrapping.Wrap,
                TextAlignment = TextAlignment.Center,
                LineHeight = 18,
                Margin = new Thickness(2, 14, 2, 6)
            });
            donateStack.Children.Add(new TextBlock
            {
                Text = "本软件永久免费 · 扫码可请作者喝杯茶",
                FontSize = 10.4,
                Foreground = Freeze(new SolidColorBrush(Color.FromRgb(0x7C, 0x82, 0x90))),
                TextAlignment = TextAlignment.Center
            });

            donateCard.Child = donateStack;
            Grid.SetColumn(donateCard, 1);
            bodyGrid.Children.Add(donateCard);

            Grid.SetRow(bodyGrid, 1);
            dialogGrid.Children.Add(bodyGrid);
            dialog.Child = dialogGrid;
            backdrop.Child = dialog;
            return backdrop;
        }

        private static Path MakeStrokeIcon(string geom, Color strokeColor)
        {
            return new Path
            {
                Data = Geometry.Parse(geom),
                Stroke = Freeze(new SolidColorBrush(strokeColor)),
                StrokeThickness = 1.5,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                StrokeLineJoin = PenLineJoin.Round,
                Width = 18,
                Height = 18,
                Stretch = Stretch.None,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
        }

        /// <summary>
        /// 离屏高分屏快照导出 (供真机 UI/UX 验收，不会误删任何真实文件)
        /// </summary>
        public void ExportHighDpiScreenshot(string outPngPath, string statePreset)
        {
            ExecutionScope captureScope = (statePreset == "sandbox" || statePreset == "charging" || statePreset == "burst" || statePreset == "vault")
                ? ExecutionScope.SandboxTargetRange
                : ExecutionScope.LiveAuthorized;

            if (captureScope == ExecutionScope.SandboxTargetRange)
                CleanEngine.SeedTargetRange(CleanEngine.GetDefaultSandboxRangeRoot());

            RunSynchronousScan(captureScope);

            if (statePreset == "drawer")
            {
                SwitchNavPage("CLEAN");
                if (_currentReport.Candidates.Count > 0 && !_currentReport.Candidates[0].IsLocked)
                {
                    _selectedCandidate = _currentReport.Candidates[0];
                    _expandedCandidateId = _currentReport.Candidates[0].Id;
                    UpdateSelectedScoreText();
                    RebuildWorkbenchList();
                }
            }
            else if (statePreset == "radar_dirs")
            {
                _radarSubTab = 0;
                SwitchNavPage("RADAR");
                RebuildWorkbenchList();
            }
            else if (statePreset == "radar")
            {
                _radarSubTab = 1;
                SwitchNavPage("RADAR");
                for (int i = 0; i < _currentReport.RadarFiles.Count; i++)
                {
                    if (_currentReport.RadarFiles[i].CanMoveToVault && !_currentReport.RadarFiles[i].IsMoved)
                        _currentReport.RadarFiles[i].IsCheckedForVault = true;
                }
                RebuildWorkbenchList();
            }
            else if (statePreset == "surge")
            {
                _radarSubTab = 2;
                SwitchNavPage("RADAR");
                RebuildWorkbenchList();
            }
            else if (statePreset == "lab")
            {
                SwitchNavPage("LAB");
            }
            else if (statePreset == "vault")
            {
                ExecuteShreddingNow();
                try
                {
                    string sbVault = CleanEngine.GetDefaultVaultRoot(ExecutionScope.SandboxTargetRange, _currentReport.ScopeRoot);
                    string expDir = System.IO.Path.Combine(sbVault, "20261108-DUE-DEMO");
                    Directory.CreateDirectory(System.IO.Path.Combine(expDir, "payload"));
                    string expFile = System.IO.Path.Combine(expDir, "payload\\Setup_Legacy_2025.exe");
                    File.WriteAllBytes(expFile, new byte[65536]);
                    string isoOld = DateTime.UtcNow.AddDays(-19).ToString("o");
                    string jsonExp = "{\"BatchId\":\"20261108-DUE-DEMO\",\"CreatedAtIso\":\"" + isoOld + "\",\"VaultFolder\":\""
                        + expDir.Replace("\\", "\\\\") + "\",\"TotalMovedBytes\":152043520,\"Files\":[{\"OriginalPath\":\"C:\\\\Downloads\\\\Setup_Legacy_2025.exe\",\"VaultStoredPath\":\""
                        + expFile.Replace("\\", "\\\\") + "\",\"Bytes\":152043520}]}";
                    File.WriteAllText(System.IO.Path.Combine(expDir, "manifest.json"), jsonExp, System.Text.Encoding.UTF8);
                    _engine.LoadVaultBatchHistory(ExecutionScope.SandboxTargetRange, _currentReport.ScopeRoot, _currentReport);
                }
                catch { }
                SwitchNavPage("VAULT");
            }
            else if (statePreset == "cover")
            {
                SwitchNavPage("CLEAN");
                ApplySheetLeftOffset(78.0);
            }
            else if (statePreset == "coverfull")
            {
                SwitchNavPage("CLEAN");
                ApplySheetLeftOffset(SheetMinLeft);
            }
            else if (statePreset == "about")
            {
                SwitchNavPage("CLEAN");
                ShowAboutModal(true);
            }
            else if (statePreset == "manual")
            {
                SwitchNavPage("CLEAN");
                ShowManualModal(true);
            }
            else if (statePreset == "sheet_mid")
            {
                SwitchNavPage("CLEAN");
                ApplySheetLeftOffset(215.0);
            }
            else if (statePreset == "labprogress" || statePreset == "labclickdetail")
            {
                SwitchNavPage("LAB");
            }

            Size sz = new Size(Width, Height);
            UIElement root = (UIElement)Content;
            root.Measure(sz);
            root.Arrange(new Rect(0, 0, sz.Width, sz.Height));
            root.UpdateLayout();

            if (statePreset == "labclickdetail" && _demoLabFirstDescTarget != null)
            {
                ShowClickDetailCard(_demoLabFirstDescTarget, _demoLabFirstDescTitle, _demoLabFirstDescBody);
                root.UpdateLayout();
            }

            if (statePreset == "labprogress" && _demoLabProgressOuter != null && _demoLabProgressFill != null && _demoLabProgressText != null)
            {
                _demoLabProgressOuter.Background = Freeze(new SolidColorBrush(Color.FromRgb(59, 17, 23)));
                _demoLabProgressFill.Background = BrCrimson;
                _demoLabProgressText.Text = "清理旧补丁 48%";
                _demoLabProgressOuter.BringIntoView();
                root.Measure(sz);
                root.Arrange(new Rect(0, 0, sz.Width, sz.Height));
                root.UpdateLayout();
                double btnW = _demoLabProgressOuter.ActualWidth > 30 ? _demoLabProgressOuter.ActualWidth : 112.0;
                _demoLabProgressFill.Width = btnW * 0.48;
                _demoLabProgressOuter.RenderTransform = new ScaleTransform(0.965, 0.965);
                root.UpdateLayout();
            }

            if (statePreset == "hovertip" && _navButtons.Count >= 2)
            {
                ShowRailHoverBadge(_navButtons[1], "查重雷达", "大文件与重复包");
            }

            if (statePreset == "charging")
            {
                double p = 0.72;
                _holdProgressFill.Width = 245 * p;
                _txtHoldAction.Text = "正在清理释放  72%";
                _kineticChamber.SetHoldProgress(p, GetCurrentlyCheckedBytes());
                _kineticChamber.StepSimulationForCapture(0.35);
                if (_scanOrbBtn != null) _scanOrbBtn.StepSimulationForCapture(0.35, false);
            }
            else if (statePreset == "scanning")
            {
                _txtHeroSubCaption.Text = "正在多线程扫描本机 C: 盘全量开源白名单...";
                _kineticChamber.StepSimulationForCapture(0.30);
                if (_scanOrbBtn != null) _scanOrbBtn.StepSimulationForCapture(0.42, true);
            }
            else if (statePreset == "burst")
            {
                // 仅在隔离演练靶场中执行真实全窗口彩色圆形粒子爆炸快照，100% 不碰工作机真实文件！
                ExecuteShreddingNow();
                _kineticChamber.StepSimulationForCapture(0.14);
                if (_fullBurstOverlay != null)
                    _fullBurstOverlay.StepBurstForCapture(0.34);
                if (_scanOrbBtn != null) _scanOrbBtn.StepSimulationForCapture(0.25, false);
            }
            else
            {
                _kineticChamber.StepSimulationForCapture(0.25);
                if (_scanOrbBtn != null) _scanOrbBtn.StepSimulationForCapture(0.35, false);
            }

            root.Measure(sz);
            root.Arrange(new Rect(0, 0, sz.Width, sz.Height));
            root.UpdateLayout();

            int pxW = (int)Math.Round(Width * 1.5);
            int pxH = (int)Math.Round(Height * 1.5);
            RenderTargetBitmap rtb = new RenderTargetBitmap(pxW, pxH, 144.0, 144.0, PixelFormats.Pbgra32);

            DrawingVisual bgVis = new DrawingVisual();
            using (DrawingContext dc = bgVis.RenderOpen())
            {
                // 温暖高级浅灰摄影棚背景，呼应参考图海报底色 #EBE7E4
                dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(0xEB, 0xE7, 0xE4)), null, new Rect(0, 0, Width, Height));
            }
            rtb.Render(bgVis);
            rtb.Render(root);

            string dir = System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(outPngPath));
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                Directory.CreateDirectory(dir);

            PngBitmapEncoder enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(rtb));
            using (FileStream fs = new FileStream(outPngPath, FileMode.Create, FileAccess.Write))
            {
                enc.Save(fs);
            }
        }
    }
}
