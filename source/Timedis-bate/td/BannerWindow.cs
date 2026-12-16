using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Windows.Forms;

namespace Timedis
{
    /// <summary>横幅独立层：只画一条横贯屏幕的文字带，不改变时钟窗口的尺寸与位置，也不拦截时钟的拖动</summary>
    internal sealed class BannerWindow : Form
    {
        private const int WS_EX_NOACTIVATE = 0x08000000;

        private Bitmap? _buffer;
        private IntPtr _screenDc;
        private IntPtr _memDc;
        private string _text = "";
        private Font? _font;
        private Color _textColor = Color.White;
        private Color _bgColor = Color.FromArgb(230, 0, 0, 0);
        private Color _outlineColor = Color.Black;
        private int _outlineWidth;
        private int _textWidth;
        private float _shift;
        private bool _rtl = true;
        private int _speedPxPerSec = 60;
        private float _progress = 1f;
        private int _opacityPct = 90;
        private Rectangle _band = Rectangle.Empty;
        private bool _shown;

        public BannerWindow()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            TopMost = true;
            BackColor = Color.Black;
            SetStyle(ControlStyles.OptimizedDoubleBuffer, true);
        }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                // 只做视觉层：不抢焦点、不拦截鼠标，露出下面的窗口
                cp.ExStyle |= Native.WS_EX_LAYERED | Native.WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | Native.WS_EX_TRANSPARENT;
                return cp;
            }
        }

        /// <summary>配置并显示横幅带；band 为屏幕坐标（整条带宽 = 全屏宽）</summary>
        public void ShowBand(string text, Font font, Color textColor, Color bgColor, Color outlineColor, int outlineWidth,
                             Rectangle band, bool rtl, int speedPxPerSec, int opacityPct)
        {
            _text = text ?? "";
            _font?.Dispose();
            _font = (Font)font.Clone();
            _textColor = textColor;
            _bgColor = bgColor;
            _outlineColor = outlineColor;
            _outlineWidth = Math.Max(0, outlineWidth);
            _rtl = rtl;
            _speedPxPerSec = Math.Max(4, speedPxPerSec);
            _opacityPct = JsonMini.Clamp(opacityPct, 10, 100);
            _progress = 0f;
            _band = band;
            MeasureText();
            _shift = _rtl ? band.Width : -_textWidth;
            Bounds = band;
            if (!_shown)
            {
                _shown = true;
                Show();
            }
            Draw();
        }

        /// <summary>播放中刷新外观（字体/颜色/描边/速度/透明度），不重置滚动进度</summary>
        public void RefreshStyle(string text, Font font, Color textColor, Color bgColor, Color outlineColor, int outlineWidth,
                                 Rectangle band, bool rtl, int speedPxPerSec, int opacityPct)
        {
            _text = text ?? "";
            _font?.Dispose();
            _font = (Font)font.Clone();
            _textColor = textColor;
            _bgColor = bgColor;
            _outlineColor = outlineColor;
            _outlineWidth = Math.Max(0, outlineWidth);
            _rtl = rtl;
            _speedPxPerSec = Math.Max(4, speedPxPerSec);
            _opacityPct = JsonMini.Clamp(opacityPct, 10, 100);
            _band = band;
            if (_shown) Bounds = band;
            if (_textWidth > 0 && (_shift > _band.Width || _shift < -_textWidth))
                _shift = _rtl ? _band.Width : -_textWidth;
            MeasureText();
            if (_shown) Draw();
        }

        public void HideBand()
        {
            _shown = false;
            _progress = 0f;
            try { Hide(); } catch { }
        }

        public void DisposeBand()
        {
            HideBand();
            _buffer?.Dispose();
            _buffer = null;
            if (_memDc != IntPtr.Zero) { try { Native.DeleteDC(_memDc); } catch { } _memDc = IntPtr.Zero; }
            if (_screenDc != IntPtr.Zero) { try { Native.ReleaseDC(IntPtr.Zero, _screenDc); } catch { } _screenDc = IntPtr.Zero; }
            _font?.Dispose();
            _font = null;
        }

        /// <summary>拖动时钟时同步水平带的位置，保持「带贴时钟上/下沿」的关系</summary>
        public void MoveBand(Rectangle band)
        {
            if (band == _band) return;
            _band = band;
            Bounds = band;
            Draw();
        }

        /// <summary>每帧推进：拉出进度 + 文字滚动，返回是否有变化</summary>
        public void Step(float progress)
        {
            bool changed = false;
            if (Math.Abs(progress - _progress) > 0.0005f)
            {
                _progress = progress;
                changed = true;
            }
            if (_textWidth > 0 && _progress > 0.02f)
            {
                float px = _speedPxPerSec * 33f / 1000f;
                if (_rtl)
                {
                    _shift -= px;
                    if (_shift < -_textWidth) _shift = _band.Width;
                }
                else
                {
                    _shift += px;
                    if (_shift > _band.Width) _shift = -_textWidth;
                }
                changed = true;
            }
            if (changed) Draw();
        }

        private void MeasureText()
        {
            if (_band.Width <= 0 || _band.Height <= 0 || _font == null)
            {
                _textWidth = 0;
                return;
            }
            using var bmp = new Bitmap(1, 1, PixelFormat.Format32bppArgb);
            using var g = Graphics.FromImage(bmp);
            _textWidth = (int)Math.Ceiling(g.MeasureString(_text, _font, PointF.Empty, StringFormat.GenericTypographic).Width);
        }

        private void Draw()
        {
            int w = _band.Width, h = _band.Height;
            var font = _font;
            if (w <= 0 || h <= 0 || font == null) return;
            if (_buffer == null || _buffer.Width != w || _buffer.Height != h)
            {
                _buffer?.Dispose();
                _buffer = new Bitmap(w, h, PixelFormat.Format32bppArgb);
            }
            var bmp = _buffer;
            using (var g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.Transparent);
                // 拉出：可见高度从 0 长到整条带
                float eased = _progress * _progress * (3f - 2f * _progress);
                int visH = (int)Math.Round(h * eased);
                if (visH <= 0) { Push(w, h); return; }
                Rectangle vis = _anchorBottom
                    ? new Rectangle(0, h - visH, w, visH)
                    : new Rectangle(0, 0, w, visH);
                using (var bg = new SolidBrush(_bgColor)) g.FillRectangle(bg, vis);
                var state = g.Save();
                g.SetClip(vis, System.Drawing.Drawing2D.CombineMode.Intersect);
                float y = (h - font.GetHeight(g)) / 2f;
                if (_outlineWidth > 0)
                {
                    using var outline = new SolidBrush(_outlineColor);
                    for (int dx = -_outlineWidth; dx <= _outlineWidth; dx++)
                        for (int dy = -_outlineWidth; dy <= _outlineWidth; dy++)
                            if (dx != 0 || dy != 0)
                                g.DrawString(_text, font, outline, vis.X + _shift + dx, y + dy, StringFormat.GenericTypographic);
                }
                using (var brush = new SolidBrush(_textColor))
                    g.DrawString(_text, font, brush, vis.X + _shift, y, StringFormat.GenericTypographic);
                g.Restore(state);
            }
            Push(w, h);
        }

        /// <summary>带贴时钟哪一侧：在时钟上方时向下展开，在下方时向上展开</summary>
        public bool AnchorBottom
        {
            get => _anchorBottom;
            set => _anchorBottom = value;
        }
        private bool _anchorBottom;

        private void Push(int w, int h)
        {
            var bmp = _buffer;
            if (bmp == null) return;
            Premultiply(bmp);
            if (_screenDc == IntPtr.Zero) _screenDc = Native.GetDC(IntPtr.Zero);
            if (_memDc == IntPtr.Zero) _memDc = Native.CreateCompatibleDC(_screenDc);
            if (_screenDc == IntPtr.Zero || _memDc == IntPtr.Zero) return;
            IntPtr hBitmap = IntPtr.Zero;
            IntPtr oldObj = IntPtr.Zero;
            try
            {
                hBitmap = bmp.GetHbitmap(Color.FromArgb(0));
                oldObj = Native.SelectObject(_memDc, hBitmap);
                var dst = new Native.POINT(_band.X, _band.Y);
                var size = new Native.SIZE(w, h);
                var src = new Native.POINT(0, 0);
                var blend = new Native.BLENDFUNCTION
                {
                    BlendOp = Native.AC_SRC_OVER,
                    SourceConstantAlpha = (byte)(_opacityPct * 255 / 100),
                    AlphaFormat = Native.AC_SRC_ALPHA,
                };
                Native.UpdateLayeredWindow(Handle, _screenDc, ref dst, ref size, _memDc, ref src, 0, ref blend, Native.ULW_ALPHA);
            }
            finally
            {
                if (oldObj != IntPtr.Zero) Native.SelectObject(_memDc, oldObj);
                if (hBitmap != IntPtr.Zero) Native.DeleteObject(hBitmap);
            }
        }

        private static unsafe void Premultiply(Bitmap bmp)
        {
            var rect = new Rectangle(0, 0, bmp.Width, bmp.Height);
            var data = bmp.LockBits(rect, ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
            try
            {
                byte* p = (byte*)data.Scan0;
                int count = bmp.Width * bmp.Height;
                for (int i = 0; i < count; i++)
                {
                    byte b = p[0], gr = p[1], r = p[2], a = p[3];
                    if (a == 0) { p[0] = p[1] = p[2] = 0; }
                    else if (a < 255)
                    {
                        p[0] = (byte)(b * a / 255);
                        p[1] = (byte)(gr * a / 255);
                        p[2] = (byte)(r * a / 255);
                    }
                    p += 4;
                }
            }
            finally { bmp.UnlockBits(data); }
        }

        // 无边框窗口不参与任务栏与切换，避免抢焦点
        protected override bool ShowWithoutActivation => true;
    }
}
