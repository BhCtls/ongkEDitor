using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.Drawing;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

using Ched.Plugins;

namespace Ched.UI
{
    public partial class HighSpeedSelectionForm : Form
    {
        public decimal SpeedRatio
        {
            get { return speedRatioBox.Value; }
            set
            {
                speedRatioBox.Value = value;
                speedRatioBox.SelectAll();
            }
        }

        public int Group
        {
            get { return (int)groupBox.Value; }
            set
            {
                groupBox.Value = value;
            }
        }

        public HighSpeedSelectionForm()
        {
            InitializeComponent();
            EditorDialogUi.ConfigureAcceptCancel(this, buttonOK, buttonCancel);

            speedRatioBox.Minimum = -10000m;
            speedRatioBox.Maximum = 10000m;
            speedRatioBox.Increment = 0.01m;
            speedRatioBox.DecimalPlaces = 2;
            speedRatioBox.Value = 1;

            groupBox.Minimum = 0;
            groupBox.Maximum = 14;
            groupBox.Value = 0;
        }
    }
}
