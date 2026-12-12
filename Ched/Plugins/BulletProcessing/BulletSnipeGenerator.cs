using System;
using System.Collections.Generic;
using System.Linq;

using Ched.Core;
using Ched.Core.Notes;
using SWF = System.Windows.Forms;

namespace Ched.Plugins
{
    /// <summary>
    /// 为指定时刻生成狙击：调整框选子弹的发射位置（PlaceOffset）与速度，
    /// 使所有子弹的轨迹（长按准星）都经过同一点 (tick, lane)，在那一刻汇聚后再散开打到各自落点。
    /// <list type="bullet">
    /// <item>tick = 编辑器的当前时刻（CurrentTick，即红色光标线；框选时就是拖动起点）。</item>
    /// <item>lane = 框选子弹 LaneIndex 的平均值。</item>
    /// </list>
    /// 至少两颗子弹；有一颗子弹早于狙击时刻、晚于狙击时刻 700ms 以上、或找不到满足条件的参数，就整体失败、不改谱面。
    ///
    /// 轨迹模型与长按准星预览（NoteView.DrawBulletTrajectoryPreview）一致：
    /// 飞行时间 F = 700ms ÷ 速度，命中前 t 毫秒时 lane = 落点 + (发射点 - 落点) × t / F。
    /// 设 Δ = 狙击 lane - 落点，rel = 发射点 - 落点（xUnit，1 lane = 2），轨迹经过狙击 lane 的时刻为命中前
    /// t = (700 / 速度) × 2Δ / rel。
    /// 参数取整：速度两位小数，PlaceOffset 取 6 的倍数（不行再取 3 的倍数），
    /// 所以不要求精确过点，只要求经过狙击 lane 的时刻在狙击 tick ±1 以内（不行再放宽到 ±3）。
    /// 先保证 ±1：依次尝试 (6 的倍数, ±1)、(3 的倍数, ±1)、(6 的倍数, ±3)、(3 的倍数, ±3)。
    /// 同一档内选速度最接近原速度的，其次时刻误差最小的，其次发射点最近的。
    /// 发射点不近于狙击点（|rel| ≥ 2|Δ|，保证狙击时刻子弹已经发射）。
    ///
    /// 发射点：直线 UPS = 子弹 x + PlaceOffset；中心 CEN = PlaceOffset；敌机 ENE 同预览按中心近似。随机偏移、自机瞄准不计。
    /// PlaceOffset 在 Damage 上、由其上子弹共用，所以算出的 PlaceOffset 不同的子弹移到复制的 Damage（位置、其余参数相同）上；
    /// Damage 上若还有未框选的子弹，原 Damage 不动，框选的子弹全部移走。
    /// </summary>
    [SlideProcessingPlugin(Target = SlideProcessingTarget.Damage, SlideCategory = false)]
    public class BulletSnipeGenerator : IScorePlugin
    {
        /// <summary>狙击点距离子弹命中的最大时间（ms）。</summary>
        public const double MaxSnipeMs = 700;
        /// <summary>与轨迹预览一致：飞行时间 = 700ms ÷ 速度。</summary>
        private const double VisibleMs = 700;
        /// <summary>PlaceOffset 相对落点的最大偏移（xUnit，= 48 lane，两倍轨道宽）。</summary>
        private const int MaxRelativeOffset = 96;
        /// <summary>速度保留的小数位数与最小值。</summary>
        private const decimal SpeedStep = 0.01m;
        private const double Epsilon = 1e-9;

        /// <summary>尝试顺序：(PlaceOffset 的倍数, 允许的 tick 误差)。</summary>
        private static readonly (int Step, int Tolerance)[] Tiers = { (6, 1), (3, 1), (6, 3), (3, 3) };

        public string DisplayName => "生成狙击";

        public void Run(IScorePluginArgs args)
        {
            var score = args.GetCurrentScore();
            var targets = BulletDuplicateHelper.GetTargetBullets(args, score);
            if (targets.Count < 2)
            {
                Fail("需要框选两个以上子弹。");
                return;
            }

            int snipeTick = (args as ScorePluginArgs)?.CurrentTick ?? args.GetSelectedRange().StartTick;

            TimeCalculator calc;
            try
            {
                calc = new TimeCalculator(score.TicksPerBeat, score.Events.BpmChangeEvents);
            }
            catch (ArgumentException)
            {
                Fail("谱面 tick 0 处没有 BPM，无法换算时间。");
                return;
            }

            double snipeTime = calc.GetTimeFromTick(snipeTick);
            double snipeLane = targets.Average(p => (double)p.LaneIndex);

            var plans = new List<SnipePlan>();
            var failed = new List<string>();
            foreach (var bullet in targets.OrderBy(p => p.Tick).ThenBy(p => p.LaneIndex))
            {
                string where = string.Format("tick {0}, lane {1}：", bullet.Tick, bullet.LaneIndex);
                if (bullet.Tick < snipeTick)
                {
                    failed.Add(where + "早于狙击时刻");
                    continue;
                }
                double ms = (calc.GetTimeFromTick(bullet.Tick) - snipeTime) * 1000;
                if (ms > MaxSnipeMs + 1e-6)
                {
                    failed.Add(where + string.Format("距狙击时刻 {0:0.#}ms，超过 {1}ms", ms, MaxSnipeMs));
                    continue;
                }
                var plan = Solve(bullet, snipeLane, snipeTick, calc);
                if (plan == null)
                {
                    failed.Add(where + "找不到适当误差下的参数");
                    continue;
                }
                plans.Add(plan);
            }

            if (failed.Count > 0)
            {
                const int maxLines = 10;
                var lines = failed.Take(maxLines).ToList();
                Fail(string.Format("生成狙击失败。）",
                    snipeTick, snipeLane, string.Join("\n", lines)));
                return;
            }

            Apply(score, plans);
            args.UpdateScore(score);
        }

        private sealed class SnipePlan
        {
            public Bullet Bullet;
            public int PlaceOffset;
            public decimal Speed;
        }

        /// <summary>按 <see cref="Tiers"/> 的顺序求 bullet 的 PlaceOffset 与速度，都不满足时返回 null。</summary>
        private static SnipePlan Solve(Bullet bullet, double snipeLane, int snipeTick, TimeCalculator calc)
        {
            double hit = calc.GetTimeFromTick(bullet.Tick);
            double ideal = (hit - calc.GetTimeFromTick(snipeTick)) * 1000;
            foreach (var tier in Tiers)
            {
                // 经过狙击 lane 的时刻（命中前 ms）允许的范围
                double msLo = (hit - calc.GetTimeFromTick(snipeTick + tier.Tolerance)) * 1000;
                double msHi = (hit - calc.GetTimeFromTick(snipeTick - tier.Tolerance)) * 1000;
                var plan = SolveWithin(bullet, snipeLane, ideal, msLo, msHi, tier.Step);
                if (plan != null) return plan;
            }
            return null;
        }

        private static SnipePlan SolveWithin(Bullet bullet, double snipeLane, double idealMs, double msLo, double msHi, int step)
        {
            int target = bullet.LaneIndex;
            // PlaceOffset = baseX + rel：UPS 相对子弹 x，CEN / ENE 是绝对 x（落点 x = 2 * lane - 24）
            int baseX = bullet.Damage.Shooter == BulletShooter.Straight ? 0 : 2 * target - Constants.LanesCount;
            decimal s0 = ClampSpeed(bullet.Speed);
            double delta = snipeLane - target;
            double absDelta = Math.Abs(delta);

            if (absDelta < Epsilon)
            {
                // 落点就在狙击 lane 上：发射点与落点同 x 时整段飞行都在狙击 lane 上，只需飞行时间覆盖到允许范围
                if (baseX % step != 0) return null;
                decimal maxSpeed = msLo <= 0 ? Bullet.MaxSpeed : FloorSpeed(VisibleMs / msLo);
                if (maxSpeed < SpeedStep) return null;
                return new SnipePlan { Bullet = bullet, PlaceOffset = baseX, Speed = Math.Min(s0, maxSpeed) };
            }

            double lo = Math.Max(msLo, Epsilon);
            if (msHi < lo) return null;

            SnipePlan best = null;
            decimal bestSpeedErr = decimal.MaxValue;
            double bestTimeErr = double.MaxValue;
            int sign = Math.Sign(delta);
            for (int mag = Math.Max(1, (int)Math.Ceiling(2 * absDelta - Epsilon)); mag <= MaxRelativeOffset; mag++)
            {
                int placeOffset = baseX + sign * mag;
                if (placeOffset % step != 0) continue;

                // 经过狙击 lane 的时刻 = k / 速度，落在 [lo, msHi] 内的速度为 [k / msHi, k / lo]
                double k = 2 * absDelta * VisibleMs / mag;
                double preferred = Math.Min(Math.Max((double)s0, k / msHi), k / lo);
                foreach (decimal s in new[] { FloorSpeed(preferred), CeilSpeed(preferred) })
                {
                    if (s < SpeedStep || s > Bullet.MaxSpeed) continue;
                    double cross = k / (double)s;
                    if (cross < lo - 1e-6 || cross > msHi + 1e-6) continue;

                    decimal speedErr = Math.Abs(s - s0);
                    double timeErr = Math.Abs(cross - idealMs);
                    // mag 递增，同等误差时保留先找到的（发射点更近）
                    if (speedErr < bestSpeedErr || (speedErr == bestSpeedErr && timeErr < bestTimeErr - 1e-6))
                    {
                        best = new SnipePlan { Bullet = bullet, PlaceOffset = placeOffset, Speed = s };
                        bestSpeedErr = speedErr;
                        bestTimeErr = timeErr;
                    }
                }
            }
            return best;
        }

        private static decimal ClampSpeed(decimal value)
        {
            return Math.Max(SpeedStep, Math.Min(Bullet.MaxSpeed, Math.Round(value, 2)));
        }

        private static decimal FloorSpeed(double value)
        {
            if (double.IsNaN(value) || value <= 0) return 0;
            return Math.Floor((decimal)Math.Min(value, 1000) / SpeedStep) * SpeedStep;
        }

        private static decimal CeilSpeed(double value)
        {
            if (double.IsNaN(value) || value <= 0) return 0;
            return Math.Ceiling((decimal)Math.Min(value, 1000) / SpeedStep) * SpeedStep;
        }

        private static void Apply(Score score, List<SnipePlan> plans)
        {
            var targetSet = new HashSet<Bullet>(plans.Select(p => p.Bullet));
            var removed = new HashSet<Bullet>();
            var newDamages = new List<Damage>();
            var newBullets = new List<Bullet>();

            foreach (var group in plans.GroupBy(p => p.Bullet.Damage))
            {
                var damage = group.Key;
                // 原 Damage 上还有未框选的子弹时不能改它的 PlaceOffset
                bool reuseDamage = !score.Notes.Bullets.Any(p => p.Damage == damage && !targetSet.Contains(p));
                foreach (var byOffset in group.GroupBy(p => p.PlaceOffset))
                {
                    if (reuseDamage)
                    {
                        damage.PlaceOffset = byOffset.Key;
                        foreach (var plan in byOffset) plan.Bullet.Speed = plan.Speed;
                        reuseDamage = false;
                        continue;
                    }

                    var newDamage = BulletDuplicateHelper.CloneDamage(damage, byOffset.Key);
                    newDamages.Add(newDamage);
                    foreach (var plan in byOffset)
                    {
                        removed.Add(plan.Bullet);
                        newBullets.Add(BulletDuplicateHelper.CloneBullet(plan.Bullet, newDamage, plan.Speed));
                    }
                }
            }

            score.Notes.Bullets.RemoveAll(p => removed.Contains(p));
            score.Notes.Damages.AddRange(newDamages);
            score.Notes.Bullets.AddRange(newBullets);
        }

        private void Fail(string message)
        {
            SWF.MessageBox.Show(message, DisplayName, SWF.MessageBoxButtons.OK, SWF.MessageBoxIcon.Warning);
        }
    }
}
