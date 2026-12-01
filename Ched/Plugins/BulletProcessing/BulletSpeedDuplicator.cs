using System;
using System.Linq;

namespace Ched.Plugins
{
    /// <summary>
    /// 复制一份差速子弹：在同一个 Damage、同一位置复制每颗目标子弹，速度 ×1.5（上限 10，保留六位小数）。
    /// 发射参数都在 Damage 上、两颗子弹共用，所以只有速度不同。
    /// </summary>
    [SlideProcessingPlugin(Target = SlideProcessingTarget.Damage, SlideCategory = false)]
    public class BulletSpeedDuplicator : IScorePlugin
    {
        public const decimal SpeedRatio = 1.5m;

        public string DisplayName => "堆叠1.5倍速差速弹";

        public void Run(IScorePluginArgs args)
        {
            var score = args.GetCurrentScore();
            var targets = BulletDuplicateHelper.GetTargetBullets(args, score);
            if (targets.Count == 0) return;

            score.Notes.Bullets.AddRange(targets.Select(p => BulletDuplicateHelper.CloneBullet(p, p.Damage, p.Speed * SpeedRatio)).ToList());
            args.UpdateScore(score);
        }
    }
}
