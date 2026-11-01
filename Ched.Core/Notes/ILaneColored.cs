using System.Drawing;

namespace Ched.Core.Notes
{
    /// <summary>
    /// 带自定义轨道颜色的音符（<see cref="ColorfulLongNoteBase"/> 派生类，如 CrushLane）。
    /// </summary>
    public interface ILaneColored
    {
        Color LaneColor { get; set; }

        string LaneColorName { get; set; }
    }
}
