using System;
using System.Collections.Generic;
using System.Linq;

using Ched.Core;
using Ched.Core.Notes;

namespace Ched.Plugins
{
    /// <summary>子弹类插件的共用部分：确定要处理的子弹、复制 Damage / 子弹。</summary>
    internal static class BulletDuplicateHelper
    {
        /// <summary>
        /// 要处理的子弹（score 为插件拿到的副本）。
        /// 从 Damage 的右键菜单运行时，取被右键（或选中）的 Damage 上的全部子弹；
        /// 从主菜单运行时，取选区内的子弹（判定同编辑器的框选：tick 在范围内、所在 lane 边界在选区左右边界之间）。
        /// 没有绑定到谱面上 Damage 的子弹不处理。
        /// </summary>
        public static List<Bullet> GetTargetBullets(IScorePluginArgs args, Score score)
        {
            var damages = score.Notes.Damages;
            var indices = (args as ScorePluginArgs)?.ContextDamageIndices;
            if (indices != null)
            {
                var targetDamages = new HashSet<Damage>(indices.Where(i => i >= 0 && i < damages.Count).Select(i => damages[i]));
                return score.Notes.Bullets.Where(p => p.Damage != null && targetDamages.Contains(p.Damage)).ToList();
            }

            var range = args.GetSelectedRange();
            if (range.SelectedLanesCount <= 0) return new List<Bullet>();
            int minTick = Math.Min(range.StartTick, range.StartTick + range.Duration);
            int maxTick = Math.Max(range.StartTick, range.StartTick + range.Duration);
            int startLane = range.StartLaneIndex;
            int endLane = range.StartLaneIndex + range.SelectedLanesCount;
            var damageSet = new HashSet<Damage>(damages);
            return score.Notes.Bullets
                .Where(p => p.Damage != null && damageSet.Contains(p.Damage))
                .Where(p => p.Tick >= minTick && p.Tick <= maxTick && p.LaneIndex >= startLane && p.LaneIndex <= endLane)
                .ToList();
        }

        /// <summary>复制 Damage 的位置与全部发射参数，PlaceOffset 换成 placeOffset。</summary>
        public static Damage CloneDamage(Damage source, int placeOffset)
        {
            var res = new Damage
            {
                Tick = source.Tick,
                Shooter = source.Shooter,
                PlaceOffset = placeOffset,
                Target = source.Target,
                Size = source.Size,
                RandomOffset = source.RandomOffset
            };
            res.SetPosition(source.LaneIndex, source.Width);
            return res;
        }

        /// <summary>在 damage 上复制一颗子弹（同一相对位置、样式），速度换成 speed（setter 里 clamp 到 0〜10、保留六位小数）。</summary>
        public static Bullet CloneBullet(Bullet source, Damage damage, decimal speed)
        {
            return new Bullet(damage, source.LaneOffset)
            {
                Speed = speed,
                Variant = source.Variant
            };
        }
    }
}
