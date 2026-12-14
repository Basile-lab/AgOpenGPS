// FormGPS.SplitField.cs - Adds the "Decoupage parcelle" entry to the field tools menu.
// Kept in its own file so that only one line is added to the original FormGPS code.
using System;
using System.Drawing;
using System.Windows.Forms;

namespace AgOpenGPS
{
    public partial class FormGPS
    {
        private ToolStripMenuItem splitFieldToolStripMenuItem;

        private void AddSplitFieldMenuItem()
        {
            splitFieldToolStripMenuItem = new ToolStripMenuItem
            {
                Font = new Font("Tahoma", 26.25F, FontStyle.Bold, GraphicsUnit.Point, 0),
                Image = Properties.Resources.Boundary,
                ImageScaling = ToolStripItemImageScaling.None,
                Name = "splitFieldToolStripMenuItem",
                Size = new Size(445, 70),
                Text = "Decoupage parcelle",
            };
            splitFieldToolStripMenuItem.Click += SplitFieldToolStripMenuItem_Click;

            // Place it right after "Headland (Build)"
            int index = toolStripBtnFieldTools.DropDownItems.IndexOf(headlandBuildToolStripMenuItem);
            if (index < 0) toolStripBtnFieldTools.DropDownItems.Add(splitFieldToolStripMenuItem);
            else toolStripBtnFieldTools.DropDownItems.Insert(index + 1, splitFieldToolStripMenuItem);
        }

        private void SplitFieldToolStripMenuItem_Click(object sender, EventArgs e)
        {
            if (!isJobStarted)
            {
                TimedMessageBox(3000, "Decoupage parcelle", "Ouvrez d'abord un champ");
                return;
            }

            if (bnd.bndList.Count == 0 || bnd.bndList[0].fenceLine.Count < 3)
            {
                TimedMessageBox(3000, "Decoupage parcelle", "Ce champ n'a pas de limite");
                return;
            }

            using (var form = new FormSplitField(this))
            {
                form.ShowDialog(this);
            }
        }
    }
}
