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
    public partial class BpmSelectionForm : Form
    {
        public double Bpm
        {
            get => (double)bpmBox.Value;
            set
            {
                bpmBox.Value = (decimal)value;
                bpmBox.SelectAll();
            }
        }

        public BpmSelectionForm()
        {
            InitializeComponent();
            EditorDialogUi.ConfigureAcceptCancel(this, buttonOK, buttonCancel);

            bpmBox.DecimalPlaces = 0;
            bpmBox.Increment = 1;
            bpmBox.Maximum = 10000;
            bpmBox.Minimum = 10;
            bpmBox.Value = 120;
        }
    }
}
