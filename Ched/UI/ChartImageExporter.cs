using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using Ched.Core;
using Ched.Core.Events;
using Ched.Core.Notes;
using Ched.Drawing;
using Ched.UI.Operations;

namespace Ched.UI
{
    /// <summary>
    /// 谱面纵条图（Ched-Image）导出。
    /// 把 Ched 内打开的 <see cref="Score"/> 渲染成一张 PNG：
    /// 横向 = 16 游戏 lane，纵向 = 时间推进；每 <see cref="Options.BarsPerColumn"/> 小节
    /// （默认 8 小节，对应“384*8 tick / 1920*8 tick”）换到下一小节的起点，向右追加一列再纵向渲染。
    /// 跳过Damage Note
    /// 平面渲染复用 <see cref="NoteView.OnPaint"/> 的既有绘制（Slide 曲线 / Crush / SLA 等），
    /// 通过一个离屏临时 <see cref="NoteView"/> 按列调用
    /// <see cref="System.Windows.Forms.Control.DrawToBitmap"/> 离屏绘制。
    /// </summary>
    public static class ChartImageExporter
    {
        /// <summary>渲染参数。</summary>
        public class Options
        {
            /// <summary>使用 MarisaBot a48a001 风格的独立渲染器。</summary>
            public bool UseNewMode { get; set; }

            /// <summary>每列容纳的小节数（默认 8）。</summary>
            public int BarsPerColumn { get; set; } = 8;

            /// <summary>1 拍占用的像素高度（默认 96，预览式高密度放大便于阅读）。</summary>
            public float PixelsPerBeat { get; set; } = 96f;

            /// <summary>每 lane 像素宽度（0 表示用编辑器默认值）。</summary>
            public int LaneWidth { get; set; } = 0;

            /// <summary>单列顶部/底部固定的像素留白。</summary>
            public int ColumnPadPx { get; set; } = 24;

            /// <summary>尾部追加的空白小节数（容纳跨列的末尾长音符跨度）。</summary>
            public int TailPadBars { get; set; } = 0;
        }

        public static Bitmap Render(Score score, Options options)
        {
            if (score == null) throw new ArgumentNullException(nameof(score));
            if (options == null) options = new Options();
            if (options.UseNewMode)
            {
                string c2s = new Components.Exporter.C2sExporter().ExportToString(new ScoreBook { Score = score });
                return MarisaChartImageExporter.Render(c2s);
            }

            int ticksPerBeat = score.TicksPerBeat;
            var bars = BuildMeasureList(score.Events, ticksPerBeat);
            if (bars.Count == 0) bars.Add((Start: 0, Length: ticksPerBeat * 4));
            int contentEnd = ComputeContentEndTick(score);
            int paddedEnd = contentEnd + options.TailPadBars * (ticksPerBeat * 4);
            var columns = PlanColumns(bars, paddedEnd, options.BarsPerColumn);
            if (columns.Count == 0) return null;

            var tiles = new List<Bitmap>();
            try
            {
                using (var nv = new NoteView(new OperationManager()))
                {
                    nv.Initialize(score);
                    nv.Editable = false;
                    nv.HideDamageNotes = true;
                    // 谱面预览图不画 Slide 的中继点与曲线控制点（只留起点与最后的终点），同编辑器的「不绘制中继点与DAMAGE」
                    nv.HideSlideJointsAndDamages = true;
                    nv.BackColor = NoteView.FieldBackColor;
                    if (options.LaneWidth > 0) nv.UnitLaneWidth = options.LaneWidth;
                    nv.UnitBeatHeight = options.PixelsPerBeat;
                    nv.ShortNoteHeight = 4;

                    int gameLaneWidth = nv.UnitLaneWidth * Constants.LanesCount
                        + nv.BorderThickness * (Constants.LanesCount - 1);
                    int tileWidth = gameLaneWidth + 60;
                    double pxPerTick = options.PixelsPerBeat / ticksPerBeat;

                    foreach (var col in columns)
                    {
                        int headTick = bars[col.StartBar].Start;
                        int endTick = col.EndBar < bars.Count ? bars[col.EndBar].Start
                            : Math.Max(paddedEnd, headTick + ticksPerBeat * 4);
                        int spanPx = (int)Math.Ceiling((endTick - headTick) * pxPerTick);
                        int clientH = Math.Max(8, spanPx + options.ColumnPadPx * 2);
                        int headFix = headTick - (int)Math.Floor(options.PixelsPerBeat / 8.0);
                        nv.ClientSize = new Size(tileWidth, clientH);
                        nv.HeadTick = headFix;

                        var bmp = new Bitmap(tileWidth, clientH);
                        try
                        {
                            nv.DrawToBitmap(bmp, new Rectangle(0, 0, bmp.Width, bmp.Height));
                        }
                        catch
                        {
                            bmp.Dispose();
                            throw;
                        }
                        tiles.Add(bmp);
                    }
                }

                if (tiles.Count == 0) return null;
                var result = new Bitmap(tiles.Sum(t => t.Width), tiles.Max(t => t.Height));
                try
                {
                    using (var g = Graphics.FromImage(result))
                    {
                        int x = 0;
                        foreach (var tile in tiles)
                        {
                            g.DrawImage(tile, x, 0, tile.Width, tile.Height);
                            x += tile.Width;
                        }
                    }
                    return result;
                }
                catch
                {
                    result.Dispose();
                    throw;
                }
            }
            finally
            {
                foreach (var tile in tiles) tile.Dispose();
            }
        }

        // A single projection is used for guides, full-width nodes and both ribbon edges.
        // Coordinates remain in NoteView's pre-flip drawing space.
        /// <summary>把小节序列切成若干列；保证覆盖到 <paramref name="paddedEnd"/> 的小节。</summary>
        private static List<(int StartBar, int EndBar)> PlanColumns(
            List<(int Start, int Length)> bars, int paddedEnd, int barsPerColumn)
        {
            int lastBar = 0;
            while (lastBar < bars.Count - 1 && bars[lastBar].Start + bars[lastBar].Length < paddedEnd) lastBar++;
            if (lastBar < 0) return new List<(int, int)>();

            var cols = new List<(int, int)>();
            int b = 0;
            int guard = 0;
            while (b <= lastBar && guard++ < 10000)
            {
                int e = Math.Min(b + Math.Max(1, barsPerColumn), lastBar + 1);
                cols.Add((b, e));
                b = e;
            }
            return cols;
        }

        /// <summary>按时间签名生成“小节”序列。口径与 NoteView.OnPaint 一致。</summary>
        private static List<(int Start, int Length)> BuildMeasureList(EventCollection events, int ticksPerBeat)
        {
            int barTick = ticksPerBeat * 4;
            var sigs = events.TimeSignatureChangeEvents.OrderBy(p => p.Tick).ToList();
            var result = new List<(int, int)>();

            for (int j = 0; j < sigs.Count; j++)
            {
                int dur = barTick * Math.Max(1, sigs[j].Numerator) / Math.Max(1, sigs[j].Denominator);
                int start = sigs[j].Tick;
                while (true)
                {
                    result.Add((start, dur));
                    start += dur;
                    if (start > 50_000_000) break; // 防御极端拍号
                    if (j < sigs.Count - 1 && start >= sigs[j + 1].Tick)
                    {
                        break; // 交给下一签名（若 start 越界则不改动到下一签名 tick，
                               // 直接在下一次循环用该 start，可能与签名起点不一致，但极少见）
                    }
                    if (result.Count > 500000) break;
                }
            }
            return result;
        }

        /// <summary>估算所有内容的末尾 tick（含长音符长度）。</summary>
        private static int ComputeContentEndTick(Score score)
        {
            long tail = 0;
            var n = score.Notes;
            void Max(long v) { if (v > tail) tail = v; }

            foreach (var x in n.Taps) Max(x.Tick);
            foreach (var x in n.ExTaps) Max(x.Tick);
            foreach (var x in n.Flicks) Max(x.Tick);
            // DAMAGE 本体不绘制，但其上的 BULLET 仍要占用时间（BULLET 的时间继承 DAMAGE）。
            foreach (var x in n.Damages) Max(x.Tick);
            foreach (var x in n.Holds) Max(x.StartTick + x.Duration);
            foreach (var x in n.Slides) Max(x.StartTick + x.GetDuration());
            foreach (var x in n.Crushes) if (x != null) { try { Max(x.EndTick); } catch { } }
            foreach (var x in n.Slas) if (x != null) { try { Max(x.EndTick); } catch { } }
            foreach (var e in score.Events.BpmChangeEvents) Max(e.Tick);
            return (int)tail;
        }
    }
}
