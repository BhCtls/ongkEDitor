using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;

using Ched.Core;
using Ched.Core.Notes;

namespace Ched.Plugins
{
    /// <summary>
    /// 图片/文字转子弹：图片、字体文字或空白画布上手绘的点阵，一个黑格生成一颗子弹。
    /// 与「图片/文字转彩色线」共用对话框（<see cref="ImageGridForm"/> 的 Bullet 模式）。
    /// <list type="bullet">
    /// <item>列 = lane 边界：第 c 列的子弹落在边界 起始边界 + c 上（25 列覆盖 0〜24）。</item>
    /// <item>行 = 时间：图像上方较晚，最下一行在起始 Tick，每行间隔「每格 Tick」。</item>
    /// <item>每个非空行一个 Damage（直线 UPS、PlaceOffset 0、固定、无随机偏移），该行的子弹放在它上面。</item>
    /// </list>
    /// 同一颗图案内速度一致，所以下落时保持原形状。
    /// </summary>
    public sealed class ImageToBulletPlugin : IScorePlugin
    {
        public string DisplayName => "图片/文字转子弹";

        private static readonly int[] SupportedColumns = { 25, 24, 16, 12, 8 };

        public void Run(IScorePluginArgs args)
        {
            var score = args.GetCurrentScore();
            var range = args.GetSelectedRange();
            var scoreArgs = args as ScorePluginArgs;
            int startTick = scoreArgs != null
                ? Math.Max(0, scoreArgs.CurrentTick)
                : Math.Max(0, Math.Min(range.StartTick, range.StartTick + range.Duration));
            int selectedDuration = Math.Abs(range.Duration);

            // 选区跨 n 个 lane 时覆盖 n + 1 个边界
            int selectedBoundaries = range.SelectedLanesCount > 0 ? range.SelectedLanesCount + 1 : 0;
            bool useSelection = SupportedColumns.Contains(selectedBoundaries);
            int columns = useSelection ? selectedBoundaries : 25;
            int startLane = useSelection
                ? range.StartLaneIndex
                : (Constants.LanesCount - (columns - 1)) / 2;

            using (var form = new ImageGridForm(ImageGridOutput.Bullet, startTick, startLane, columns, selectedDuration))
            {
                if (form.ShowDialog() != DialogResult.OK) return;

                var damages = new List<Damage>();
                var bullets = new List<Bullet>();
                ImageToBulletConverter.Create(
                    form.BinaryCells,
                    form.StartTick,
                    form.StartLane,
                    form.TickPerRow,
                    form.BulletVariant,
                    form.BulletSpeed,
                    form.BulletSize,
                    damages,
                    bullets);

                score.Notes.Damages.AddRange(damages);
                score.Notes.Bullets.AddRange(bullets);
                args.UpdateScore(score);

                MessageBox.Show(
                    string.Format("已生成 {0} 颗子弹（{1} 个弹幕组）。", bullets.Count, damages.Count),
                    DisplayName,
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
            }
        }
    }

    internal static class ImageToBulletConverter
    {
        /// <summary>超过这个数量时生成前要求确认。</summary>
        public const int ConfirmBulletCount = 3000;

        public static int CountOccupiedRows(bool[,] cells)
        {
            if (cells == null) return 0;
            int count = 0;
            for (int row = 0; row < cells.GetLength(0); row++)
            {
                for (int column = 0; column < cells.GetLength(1); column++)
                {
                    if (!cells[row, column]) continue;
                    count++;
                    break;
                }
            }
            return count;
        }

        public static void Create(
            bool[,] cells,
            int startTick,
            int startLane,
            int tickPerRow,
            BulletVariant variant,
            decimal speed,
            BulletSize size,
            List<Damage> damages,
            List<Bullet> bullets)
        {
            if (cells == null) throw new ArgumentNullException("cells");
            if (startTick < 0) throw new ArgumentOutOfRangeException("startTick");
            if (tickPerRow <= 0) throw new ArgumentOutOfRangeException("tickPerRow");

            int rows = cells.GetLength(0);
            int columns = cells.GetLength(1);
            for (int timeRow = 0; timeRow < rows; timeRow++)
            {
                // 图像上方 = 较晚
                int imageRow = rows - timeRow - 1;
                var occupied = new List<int>();
                for (int column = 0; column < columns; column++)
                {
                    if (cells[imageRow, column]) occupied.Add(column);
                }
                if (occupied.Count == 0) continue;

                int minColumn = occupied[0];
                int maxColumn = occupied[occupied.Count - 1];
                int lane = startLane + minColumn;
                int width = maxColumn - minColumn;
                int shift = 0;
                if (width == 0)
                {
                    // Damage 宽度至少 1；单颗子弹在右边界上时 Damage 向左放，子弹偏移 1
                    width = 1;
                    if (lane + 1 > Constants.LanesCount)
                    {
                        lane -= 1;
                        shift = 1;
                    }
                }

                var damage = new Damage
                {
                    Tick = startTick + timeRow * tickPerRow,
                    Shooter = BulletShooter.Straight,
                    PlaceOffset = 0,
                    Target = BulletTarget.Fixed,
                    Size = size,
                    RandomOffset = 0
                };
                damage.SetPosition(lane, width);
                damages.Add(damage);

                foreach (int column in occupied)
                {
                    bullets.Add(new Bullet(damage, column - minColumn + shift)
                    {
                        Speed = speed,
                        Variant = variant
                    });
                }
            }
        }
    }
}
