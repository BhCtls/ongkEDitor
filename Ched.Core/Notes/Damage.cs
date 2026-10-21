using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Ched.Core.Notes
{
    /// <summary>
    /// 弹幕组。保存一组子弹共用的发射参数，<see cref="Bullet"/> 放在它上面：
    /// 子弹的时间就是它的时间，横向位置相对它的左端保存，移动/镜像它时子弹整体跟随。
    /// </summary>
    [Newtonsoft.Json.JsonObject(Newtonsoft.Json.MemberSerialization.OptIn)]
    public class Damage : TappableBase
    {
        [Newtonsoft.Json.JsonProperty]
        private BulletShooter shooter = BulletShooter.Straight;
        [Newtonsoft.Json.JsonProperty]
        private int placeOffset;
        [Newtonsoft.Json.JsonProperty]
        private BulletTarget target = BulletTarget.Fixed;
        [Newtonsoft.Json.JsonProperty]
        private BulletSize size = BulletSize.Normal;
        [Newtonsoft.Json.JsonProperty]
        private int randomOffset;

        /// <summary>发射位置。</summary>
        public BulletShooter Shooter
        {
            get { return shooter; }
            set { shooter = value; }
        }

        /// <summary>发射位置的水平偏移量（单位：OGKR 的 xUnit，1 lane = 2 xUnit）。对应 BPL 的 placeOffset。</summary>
        public int PlaceOffset
        {
            get { return placeOffset; }
            set { placeOffset = value; }
        }

        /// <summary>瞄准规则。</summary>
        public BulletTarget Target
        {
            get { return target; }
            set { target = value; }
        }

        /// <summary>子弹大小。</summary>
        public BulletSize Size
        {
            get { return size; }
            set { size = value; }
        }

        /// <summary>随机偏移量（单位：OGKR 的 xUnit）。对应 BPL 的 randDiffPos：实际射向 ±该值范围内的随机整数位置。</summary>
        public int RandomOffset
        {
            get { return randomOffset; }
            set { randomOffset = value; }
        }
    }

    /// <summary>弹幕的发射位置。</summary>
    public enum BulletShooter
    {
        /// <summary>直线 UPS</summary>
        Straight,
        /// <summary>中心 CEN</summary>
        Center,
        /// <summary>由敌机决定 ENE，实际看似下雪</summary>
        Snow
    }

    /// <summary>弹幕的瞄准规则。</summary>
    public enum BulletTarget
    {
        /// <summary>固定</summary>
        Fixed,
        /// <summary>自机</summary>
        Player
    }

    /// <summary>子弹大小。</summary>
    public enum BulletSize
    {
        /// <summary>一般</summary>
        Normal,
        /// <summary>扩大</summary>
        Large
    }
}
