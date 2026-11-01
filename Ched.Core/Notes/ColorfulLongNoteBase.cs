using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Ched.Core.Notes
{
    [Newtonsoft.Json.JsonObject(Newtonsoft.Json.MemberSerialization.OptIn)]
    public abstract class ColorfulLongNoteBase : NoteBase, ILaneColored
    {
        [Newtonsoft.Json.JsonProperty]
        private Color laneColor;
        [Newtonsoft.Json.JsonProperty]
        private string laneColorName;

        public Color LaneColor
        {
            get { return laneColor; }
            set { laneColor = value; }
        }

        public string LaneColorName
        {
            get { return laneColorName; }
            set { laneColorName = value; }
        }

        public void SetColorFromStr(string colorStr)
        {
            LaneColorHelper.SetColorFromStr(this, colorStr);
        }
    }
}