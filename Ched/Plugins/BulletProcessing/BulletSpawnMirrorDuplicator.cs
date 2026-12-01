using System;
using System.Collections.Generic;
using System.Linq;

using Ched.Core;
using Ched.Core.Notes;

namespace Ched.Plugins
{
    /// <summary>
    /// 复制一份发射位置镜像的子弹：落点（子弹本身的位置）不变，发射位置以轨道中心（x = 0）左右镜像。
    /// PlaceOffset 在 Damage 上、由它上面的子弹共用，所以复制品放在新复制的 Damage（位置、其余参数相同）上。
    /// 官方渲染器的发射位置 = 基准 + PlaceOffset，基准：CEN 为 0，UPS 为子弹的 x，ENE 为敌机的 x（单位 xUnit，1 lane = 2）。
    /// <list type="bullet">
    /// <item>中心（CEN）：发射位置就是 PlaceOffset，取相反数。</item>
    /// <item>直线（UPS）：发射位置 = x + PlaceOffset，镜像后为 -(x + PlaceOffset)，
    /// 落点 x 不变，所以新 PlaceOffset = -2x - PlaceOffset。x 不同的子弹 PlaceOffset 不同，按 x 各复制一个 Damage。</item>
    /// <item>敌机（ENE）：敌机位置在编辑器里未知，只把相对敌机的 PlaceOffset 取相反数。</item>
    /// </list>
    /// </summary>
    [SlideProcessingPlugin(Target = SlideProcessingTarget.Damage, SlideCategory = false)]
    public class BulletSpawnMirrorDuplicator : IScorePlugin
    {
        public string DisplayName => "堆叠镜像发射子弹";

        public void Run(IScorePluginArgs args)
        {
            var score = args.GetCurrentScore();
            var targets = BulletDuplicateHelper.GetTargetBullets(args, score);
            if (targets.Count == 0) return;

            var newDamages = new List<Damage>();
            var newBullets = new List<Bullet>();
            foreach (var group in targets.GroupBy(p => p.Damage))
            {
                var source = group.Key;
                if (source.Shooter == BulletShooter.Straight)
                {
                    foreach (var lane in group.GroupBy(p => p.LaneIndex))
                    {
                        // 与导出一致：x = 2 * lane - 24
                        int x = 2 * lane.Key - Constants.LanesCount;
                        var damage = BulletDuplicateHelper.CloneDamage(source, -2 * x - source.PlaceOffset);
                        newDamages.Add(damage);
                        newBullets.AddRange(lane.Select(p => BulletDuplicateHelper.CloneBullet(p, damage, p.Speed)));
                    }
                }
                else
                {
                    var damage = BulletDuplicateHelper.CloneDamage(source, -source.PlaceOffset);
                    newDamages.Add(damage);
                    newBullets.AddRange(group.Select(p => BulletDuplicateHelper.CloneBullet(p, damage, p.Speed)));
                }
            }

            score.Notes.Damages.AddRange(newDamages);
            score.Notes.Bullets.AddRange(newBullets);
            args.UpdateScore(score);
        }
    }
}
