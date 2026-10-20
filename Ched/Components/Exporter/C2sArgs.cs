using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Ched.Components.Exporter
{
    public class C2sArgs
    {
        public string SoundFileName { get; set; } = "bgm.wav";
        public double SoundOffset { get; set; }
        public string JacketFilePath { get; set; } = "jacket.png";
        public int TicksPerBeat { get; set; } = 480;
    }
}