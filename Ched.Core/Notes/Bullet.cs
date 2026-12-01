using System;
using System.Collections.Generic;
using System.Linq;

namespace Ched.Core.Notes
{
    /// <summary>
    /// 子弹。只能放在 <see cref="Notes.Damage"/>（弹幕组）上，宽度固定为 1。
    /// 时间继承 Damage；横向位置以“相对 Damage 左端的 lane 边界偏移”保存（0〜Damage.Width），
    /// 因此 Damage 移动/镜像时子弹整体跟随，相对位置不变。
    /// 与 BELL 一样，<see cref="LaneIndex"/> 表示 lane 的左边界（子弹中心落在边界上）。
    /// </summary>
    [Newtonsoft.Json.JsonObject(Newtonsoft.Json.MemberSerialization.OptIn)]
    public class Bullet : INotePosition
    {
        public const decimal MinSpeed = 0m;
        public const decimal MaxSpeed = 10m;
        public const decimal DefaultSpeed = 1m;
        /// <summary>速度保留的小数位数。</summary>
        public const int SpeedDecimals = 6;

        [Newtonsoft.Json.JsonProperty]
        private Damage damage;
        [Newtonsoft.Json.JsonProperty]
        private int laneOffset;
        [Newtonsoft.Json.JsonProperty]
        private decimal speed = DefaultSpeed;
        [Newtonsoft.Json.JsonProperty]
        private BulletVariant variant;

        /// <summary>所在的弹幕组。</summary>
        public Damage Damage { get { return damage; } }

        /// <summary>时间继承 Damage。</summary>
        public int Tick { get { return damage == null ? 0 : damage.Tick; } }

        /// <summary>相对 Damage 左端的 lane 边界偏移（0〜Damage.Width，超出范围时取边界值）。</summary>
        public int LaneOffset
        {
            get { return laneOffset; }
            set { laneOffset = Math.Max(0, damage == null ? value : Math.Min(damage.Width, value)); }
        }

        /// <summary>子弹所在的 lane 边界（= Damage 左端 + 偏移）。</summary>
        public int LaneIndex { get { return (damage == null ? 0 : damage.LaneIndex) + laneOffset; } }

        /// <summary>宽度固定为 1。</summary>
        public int Width { get { return 1; } }

        /// <summary>下落速度（0〜10，保留六位小数，同官方谱面 BPL 的 0.830000）。</summary>
        public decimal Speed
        {
            get { return speed; }
            set { speed = Math.Min(MaxSpeed, Math.Max(MinSpeed, Math.Round(value, SpeedDecimals))); }
        }

        /// <summary>子弹样式（颜色 × 形状）。</summary>
        public BulletVariant Variant
        {
            get { return variant; }
            set { variant = value; }
        }

        public Bullet()
        {
        }

        public Bullet(Damage damage, int laneOffset)
        {
            this.damage = damage;
            LaneOffset = laneOffset;
        }

        public BulletState CaptureState()
        {
            return new BulletState(damage, laneOffset, speed, variant);
        }

        public void RestoreState(BulletState state)
        {
            damage = state.Damage;
            laneOffset = state.LaneOffset;
            speed = state.Speed;
            variant = state.Variant;
        }
    }

    /// <summary>
    /// 子弹的状态快照（所在的 Damage、相对偏移、速度、样式），用于撤销/重做。
    /// 偏移相对 Damage 保存，因此与 Damage 自身的移动操作互不影响撤销顺序。
    /// </summary>
    public sealed class BulletState
    {
        public Damage Damage { get; }
        public int LaneOffset { get; }
        public decimal Speed { get; }
        public BulletVariant Variant { get; }

        public BulletState(Damage damage, int laneOffset, decimal speed, BulletVariant variant)
        {
            Damage = damage;
            LaneOffset = laneOffset;
            Speed = speed;
            Variant = variant;
        }

        public bool SameAs(BulletState other)
        {
            return other != null && Damage == other.Damage && LaneOffset == other.LaneOffset
                && Speed == other.Speed && Variant == other.Variant;
        }
    }

    /// <summary>
    /// 子弹样式：（常规、紫色、橙色）×（圆形、梯形、针型）共九种。
    /// 按颜色优先排列，单击子弹时按此顺序轮换。
    /// </summary>
    public enum BulletVariant
    {
        NormalCircle,
        NormalTrapezoid,
        NormalNeedle,
        PurpleCircle,
        PurpleTrapezoid,
        PurpleNeedle,
        OrangeCircle,
        OrangeTrapezoid,
        OrangeNeedle
    }

    public enum BulletColor
    {
        /// <summary>常规 NML</summary>
        Normal,
        /// <summary>紫色 STR</summary>
        Purple,
        /// <summary>橙色 DNG</summary>
        Orange
    }

    public enum BulletShape
    {
        /// <summary>圆形 CIR</summary>
        Circle,
        /// <summary>梯形 SQR</summary>
        Trapezoid,
        /// <summary>针型 NDL</summary>
        Needle
    }

    public static class BulletVariants
    {
        private const int ShapeCount = 3;

        /// <summary>全部九种样式（轮换顺序）。</summary>
        public static IReadOnlyList<BulletVariant> All { get; } = Enum.GetValues(typeof(BulletVariant)).Cast<BulletVariant>().ToList();

        public static BulletColor GetColor(BulletVariant variant)
        {
            return (BulletColor)((int)variant / ShapeCount);
        }

        public static BulletShape GetShape(BulletVariant variant)
        {
            return (BulletShape)((int)variant % ShapeCount);
        }

        /// <summary>轮换到下一种样式（最后一种之后回到第一种）。</summary>
        public static BulletVariant Next(BulletVariant variant)
        {
            return All[((int)variant + 1) % All.Count];
        }

        public static string DisplayName(BulletVariant variant)
        {
            string color;
            switch (GetColor(variant))
            {
                case BulletColor.Purple: color = "紫色"; break;
                case BulletColor.Orange: color = "橙色"; break;
                default: color = "常规"; break;
            }
            string shape;
            switch (GetShape(variant))
            {
                case BulletShape.Trapezoid: shape = "梯形"; break;
                case BulletShape.Needle: shape = "针型"; break;
                default: shape = "圆形"; break;
            }
            return color + shape;
        }
    }
}
