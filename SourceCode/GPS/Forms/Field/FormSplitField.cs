// FormSplitField.cs - Split the open field in two parcels with a cut line parallel
// to a reference edge. The result is written to copies of the field folder,
// the original field is never modified. The UI is built in code (no designer
// file) to keep this feature easy to carry over to new AgOpenGPS versions.
using AgOpenGPS.Controls;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Windows.Forms;

namespace AgOpenGPS
{
    public class FormSplitField : Form
    {
        private readonly FormGPS mf;

        private readonly List<SplitPoint> outer = new List<SplitPoint>();
        private readonly List<List<SplitPoint>> holes = new List<List<SplitPoint>>();
        private readonly List<bool> holesDriveThru = new List<bool>();

        private int selectedEdge = -1;
        private SplitPoint refPoint;
        private SplitPoint refA;
        private SplitPoint refB;
        private SplitPoint normal = new SplitPoint(1, 0);
        private SplitResult result;
        private bool busy;

        // Map transform
        private double minE, maxE, minN, maxN, scale;

        private readonly SplitCanvas canvas;
        private readonly NudlessNumericUpDown nudHeading;
        private readonly NudlessNumericUpDown nudArea;
        private readonly Label lblInfo;
        private readonly Label lblResult;
        private readonly CheckBox chkCreateB;
        private readonly Button btnCreate;

        public FormSplitField(Form callingForm)
        {
            mf = callingForm as FormGPS;

            Text = "Decoupage parcelle";
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ClientSize = new Size(1000, 620);
            Font = new Font("Tahoma", 12F, FontStyle.Bold);
            BackColor = Color.WhiteSmoke;

            canvas = new SplitCanvas
            {
                Location = new Point(8, 8),
                Size = new Size(600, 604),
                BackColor = Color.White,
                BorderStyle = BorderStyle.FixedSingle,
            };
            canvas.Paint += Canvas_Paint;
            canvas.MouseDown += Canvas_MouseDown;
            Controls.Add(canvas);

            int x = 620;
            int w = 370;

            lblInfo = new Label
            {
                Location = new Point(x, 8),
                Size = new Size(w, 90),
                Text = "1. Touchez le bord de reference sur le dessin.",
            };
            Controls.Add(lblInfo);

            Controls.Add(new Label { Location = new Point(x, 105), Size = new Size(w, 26), Text = "Cap de la ligne (deg)" });
            nudHeading = new NudlessNumericUpDown
            {
                Location = new Point(x, 132),
                Size = new Size(170, 40),
                Font = new Font("Tahoma", 20F, FontStyle.Bold),
                DecimalPlaces = 1,
                Minimum = 0,
                Maximum = 360,
                TextAlign = HorizontalAlignment.Center,
                Enabled = false,
            };
            nudHeading.Click += (s, e) =>
            {
                if (nudHeading.ShowKeypad(this)) HeadingChanged();
            };
            Controls.Add(nudHeading);

            var btnFlip = new Button
            {
                Location = new Point(x + 185, 128),
                Size = new Size(185, 48),
                Text = "Inverser cote",
                BackColor = Color.Gainsboro,
            };
            btnFlip.Click += (s, e) =>
            {
                if (selectedEdge < 0) return;
                normal = new SplitPoint(-normal.E, -normal.N);
                Compute();
            };
            Controls.Add(btnFlip);

            Controls.Add(new Label { Location = new Point(x, 190), Size = new Size(w, 26), Text = "Surface partie A (ha)" });
            nudArea = new NudlessNumericUpDown
            {
                Location = new Point(x, 217),
                Size = new Size(170, 40),
                Font = new Font("Tahoma", 20F, FontStyle.Bold),
                DecimalPlaces = 2,
                Minimum = 0,
                Maximum = 100000,
                TextAlign = HorizontalAlignment.Center,
            };
            nudArea.Click += (s, e) =>
            {
                if (nudArea.ShowKeypad(this)) Compute();
            };
            Controls.Add(nudArea);

            lblResult = new Label
            {
                Location = new Point(x, 270),
                Size = new Size(w, 150),
                Font = new Font("Tahoma", 12F, FontStyle.Regular),
            };
            Controls.Add(lblResult);

            chkCreateB = new CheckBox
            {
                Location = new Point(x, 428),
                Size = new Size(w, 30),
                Text = "Creer aussi la partie B",
                Checked = true,
            };
            Controls.Add(chkCreateB);

            btnCreate = new Button
            {
                Location = new Point(x, 470),
                Size = new Size(w, 64),
                Text = "Creer les parcelles",
                BackColor = Color.LightGreen,
                Enabled = false,
            };
            btnCreate.Click += BtnCreate_Click;
            Controls.Add(btnCreate);

            var btnClose = new Button
            {
                Location = new Point(x, 545),
                Size = new Size(w, 64),
                Text = "Fermer",
                BackColor = Color.Gainsboro,
                DialogResult = DialogResult.Cancel,
            };
            Controls.Add(btnClose);
            CancelButton = btnClose;

            LoadBoundary();
        }

        private void LoadBoundary()
        {
            if (mf == null || mf.bnd == null || mf.bnd.bndList.Count == 0) return;

            foreach (var p in mf.bnd.bndList[0].fenceLine)
            {
                outer.Add(new SplitPoint(p.easting, p.northing));
            }

            for (int i = 1; i < mf.bnd.bndList.Count; i++)
            {
                var h = new List<SplitPoint>();
                foreach (var p in mf.bnd.bndList[i].fenceLine)
                {
                    h.Add(new SplitPoint(p.easting, p.northing));
                }
                holes.Add(h);
                holesDriveThru.Add(mf.bnd.bndList[i].isDriveThru);
            }

            if (outer.Count < 3) return;

            minE = minN = double.MaxValue;
            maxE = maxN = double.MinValue;
            foreach (var p in outer)
            {
                minE = Math.Min(minE, p.E);
                maxE = Math.Max(maxE, p.E);
                minN = Math.Min(minN, p.N);
                maxN = Math.Max(maxN, p.N);
            }

            double total = FieldSplitter.NetArea(outer, holes);
            nudArea.Value = (decimal)Math.Round(total / 20000.0, 2);
            ShowResult();
        }

        // ---------- Map drawing ----------

        private void UpdateTransform()
        {
            double w = Math.Max(1, maxE - minE);
            double h = Math.Max(1, maxN - minN);
            scale = Math.Min((canvas.ClientSize.Width - 40) / w, (canvas.ClientSize.Height - 40) / h);
        }

        private PointF ToScreen(SplitPoint p)
        {
            float sx = (float)(((p.E - minE) * scale) + ((canvas.ClientSize.Width - ((maxE - minE) * scale)) / 2));
            float sy = (float)(canvas.ClientSize.Height - (((p.N - minN) * scale) + ((canvas.ClientSize.Height - ((maxN - minN) * scale)) / 2)));
            return new PointF(sx, sy);
        }

        private SplitPoint ToWorld(Point pt)
        {
            double e = ((pt.X - ((canvas.ClientSize.Width - ((maxE - minE) * scale)) / 2)) / scale) + minE;
            double n = ((canvas.ClientSize.Height - pt.Y - ((canvas.ClientSize.Height - ((maxN - minN) * scale)) / 2)) / scale) + minN;
            return new SplitPoint(e, n);
        }

        private PointF[] ToScreen(IList<SplitPoint> poly)
        {
            var arr = new PointF[poly.Count];
            for (int i = 0; i < poly.Count; i++) arr[i] = ToScreen(poly[i]);
            return arr;
        }

        private void Canvas_Paint(object sender, PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            if (outer.Count < 3)
            {
                g.DrawString("Pas de limite de champ", Font, Brushes.Red, 20, 20);
                return;
            }

            UpdateTransform();

            if (result != null)
            {
                FillPart(g, result.OuterA, result.HolesA, Color.FromArgb(120, 120, 220, 120));
                FillPart(g, result.OuterB, result.HolesB, Color.FromArgb(120, 250, 190, 90));
            }

            using (var pen = new Pen(Color.Black, 2))
            {
                g.DrawPolygon(pen, ToScreen(outer));
            }
            using (var pen = new Pen(Color.DimGray, 2))
            {
                foreach (var h in holes)
                {
                    if (h.Count > 2) g.DrawPolygon(pen, ToScreen(h));
                }
            }

            if (selectedEdge >= 0)
            {
                using (var pen = new Pen(Color.Red, 6))
                {
                    g.DrawLine(pen, ToScreen(refA), ToScreen(refB));
                }
            }

            if (result != null && result.OuterA.Count > 2 && result.OuterB.Count > 2)
            {
                FieldSplitter.CutLineEnds(outer, normal, result.CutValue, out SplitPoint a, out SplitPoint b);
                using (var pen = new Pen(Color.Blue, 3) { DashStyle = DashStyle.Dash })
                {
                    g.DrawLine(pen, ToScreen(a), ToScreen(b));
                }

                DrawLabel(g, "A", result.OuterA);
                DrawLabel(g, "B", result.OuterB);
            }

            g.DrawString("N", Font, Brushes.Black, canvas.ClientSize.Width - 28, 6);
        }

        private void FillPart(Graphics g, List<SplitPoint> poly, List<List<SplitPoint>> partHoles, Color color)
        {
            if (poly.Count < 3) return;
            using (var path = new GraphicsPath(FillMode.Alternate))
            using (var brush = new SolidBrush(color))
            {
                path.AddPolygon(ToScreen(poly));
                foreach (var h in partHoles)
                {
                    if (h.Count > 2) path.AddPolygon(ToScreen(h));
                }
                g.FillPath(brush, path);
            }
        }

        private void DrawLabel(Graphics g, string text, List<SplitPoint> poly)
        {
            double e = 0;
            double n = 0;
            foreach (var p in poly)
            {
                e += p.E;
                n += p.N;
            }
            var c = ToScreen(new SplitPoint(e / poly.Count, n / poly.Count));
            using (var f = new Font("Tahoma", 22F, FontStyle.Bold))
            {
                g.DrawString(text, f, Brushes.Black, c.X - 12, c.Y - 16);
            }
        }

        // ---------- Reference edge ----------

        private void Canvas_MouseDown(object sender, MouseEventArgs e)
        {
            if (outer.Count < 3) return;
            UpdateTransform();

            SplitPoint w = ToWorld(e.Location);
            double best = double.MaxValue;
            int bestIdx = -1;
            for (int i = 0; i < outer.Count; i++)
            {
                double d = DistToSegment(w, outer[i], outer[(i + 1) % outer.Count]);
                if (d < best)
                {
                    best = d;
                    bestIdx = i;
                }
            }

            // Tap must be close to the boundary (30 pixels)
            if (bestIdx < 0 || best * scale > 30) return;

            SelectEdge(bestIdx);
        }

        private void SelectEdge(int idx)
        {
            selectedEdge = idx;

            // Use a chord of about 25 m each side, so the heading is not
            // disturbed by the small steps of a recorded boundary
            refA = Walk(idx, -1, 25.0);
            refB = Walk((idx + 1) % outer.Count, 1, 25.0);
            refPoint = refA;
            normal = FieldSplitter.InwardNormal(outer, refA, refB);

            double heading = Math.Atan2(refB.E - refA.E, refB.N - refA.N);
            if (heading < 0) heading += Math.PI * 2;
            heading = Math.Round(heading * 180.0 / Math.PI, 1);
            if (heading >= 360) heading = 0;

            busy = true;
            nudHeading.Enabled = true;
            nudHeading.Value = (decimal)heading;
            busy = false;

            Compute();
        }

        // Walk along the boundary from a vertex until a given distance is covered
        private SplitPoint Walk(int start, int dir, double distance)
        {
            int cnt = outer.Count;
            int i = start;
            double done = 0;
            for (int k = 0; k < cnt / 4; k++)
            {
                int next = ((i + dir) % cnt + cnt) % cnt;
                double seg = Dist(outer[i], outer[next]);
                if (done + seg > distance) break;
                done += seg;
                i = next;

                // Stop at a sharp corner
                int after = ((next + dir) % cnt + cnt) % cnt;
                if (Angle(outer[i], outer[after], outer[((i - dir) % cnt + cnt) % cnt]) > 0.35) break;
            }
            return outer[i];
        }

        private static double Angle(SplitPoint p, SplitPoint ahead, SplitPoint behind)
        {
            double a1 = Math.Atan2(ahead.E - p.E, ahead.N - p.N);
            double a2 = Math.Atan2(p.E - behind.E, p.N - behind.N);
            double d = Math.Abs(a1 - a2);
            if (d > Math.PI) d = (2 * Math.PI) - d;
            return d;
        }

        private void HeadingChanged()
        {
            if (busy || selectedEdge < 0) return;
            double heading = (double)nudHeading.Value * Math.PI / 180.0;
            normal = FieldSplitter.NormalForHeading(heading, normal);

            // Rotate the drawn reference segment around its start point
            double len = Dist(refA, refB);
            SplitPoint u = FieldSplitter.Direction(heading);
            if (((refB.E - refA.E) * u.E) + ((refB.N - refA.N) * u.N) < 0) u = new SplitPoint(-u.E, -u.N);
            refB = new SplitPoint(refA.E + (u.E * len), refA.N + (u.N * len));
            Compute();
        }

        // ---------- Computation ----------

        private void Compute()
        {
            if (outer.Count < 3 || selectedEdge < 0)
            {
                ShowResult();
                return;
            }

            double target = (double)nudArea.Value * 10000.0;
            result = FieldSplitter.Split(outer, holes, refPoint, normal, target);
            ShowResult();
            canvas.Invalidate();
        }

        private void ShowResult()
        {
            var ci = CultureInfo.CurrentCulture;
            double total = FieldSplitter.NetArea(outer, holes);
            string s = "Surface du champ : " + (total / 10000.0).ToString("N2", ci) + " ha";

            if (result != null)
            {
                s += "\r\nPartie A (vert) : " + (result.AreaA / 10000.0).ToString("N2", ci) + " ha";
                s += "\r\nPartie B (orange) : " + (result.AreaB / 10000.0).ToString("N2", ci) + " ha";
                s += "\r\nDistance au bord : " + Math.Abs(result.DistanceFromReference).ToString("N1", ci) + " m";
                if (!result.TargetReached) s += "\r\nSurface demandee impossible";
                lblInfo.Text = "Bord choisi. Vous pouvez corriger le cap, changer la surface ou toucher un autre bord.";
            }

            lblResult.Text = s;
            btnCreate.Enabled = result != null && result.TargetReached && result.OuterA.Count > 2 && result.OuterB.Count > 2;
        }

        // ---------- Field copies ----------

        private void BtnCreate_Click(object sender, EventArgs e)
        {
            if (result == null) return;

            string fieldName = mf.currentFieldDirectory;
            string srcDir = Path.Combine(RegistrySettings.fieldsDirectory, fieldName);
            if (!Directory.Exists(srcDir))
            {
                MessageBox.Show(this, "Dossier du champ introuvable :\r\n" + srcDir, Text);
                return;
            }

            try
            {
                // Make sure the boundary on disk is the one shown
                mf.FileSaveBoundary();

                var created = new List<string>();
                created.Add(CreatePart(srcDir, fieldName, "A", result.OuterA, result.HolesA, result.HoleIndexA, result.AreaA));
                if (chkCreateB.Checked)
                {
                    created.Add(CreatePart(srcDir, fieldName, "B", result.OuterB, result.HolesB, result.HoleIndexB, result.AreaB));
                }

                MessageBox.Show(this,
                    "Parcelles creees :\r\n\r\n" + string.Join("\r\n", created) +
                    "\r\n\r\nLe champ d'origine n'est pas modifie.\r\nFermez ce champ puis ouvrez la parcelle voulue." +
                    "\r\nPensez a recreer la fourriere (headland) si vous en utilisez une.",
                    Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
                Close();
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Erreur pendant la creation :\r\n" + ex.Message, Text,
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private string CreatePart(string srcDir, string fieldName, string part,
            List<SplitPoint> partOuter, List<List<SplitPoint>> partHoles, List<int> holeIndex, double area)
        {
            string baseName = fieldName + " decoupe " + part + " " +
                (area / 10000.0).ToString("0.00", CultureInfo.InvariantCulture).Replace('.', ',') + "ha";
            string name = baseName;
            int k = 2;
            while (Directory.Exists(Path.Combine(RegistrySettings.fieldsDirectory, name)))
            {
                name = baseName + " (" + k + ")";
                k++;
            }

            string dstDir = Path.Combine(RegistrySettings.fieldsDirectory, name);
            CopyDirectory(srcDir, dstDir);

            var list = new List<CBoundaryList> { MakeBoundary(partOuter, 0, false) };
            for (int i = 0; i < partHoles.Count; i++)
            {
                bool driveThru = holeIndex[i] < holesDriveThru.Count && holesDriveThru[holeIndex[i]];
                list.Add(MakeBoundary(partHoles[i], list.Count, driveThru));
            }
            AgOpenGPS.IO.BoundaryFiles.Save(dstDir, list);

            // Headland and tram lines were built for the old boundary
            DeleteIfExists(Path.Combine(dstDir, "Headland.txt"));
            DeleteIfExists(Path.Combine(dstDir, "Tram.txt"));

            return name;
        }

        private static CBoundaryList MakeBoundary(List<SplitPoint> poly, int idx, bool driveThru)
        {
            var b = new CBoundaryList();
            foreach (var p in poly)
            {
                b.fenceLine.Add(new vec3(p.E, p.N, 0));
            }
            b.isDriveThru = driveThru;
            b.CalculateFenceArea(idx, cleanIntersections: false);
            b.CalculateFenceLineHeadings();
            return b;
        }

        private static void CopyDirectory(string src, string dst)
        {
            Directory.CreateDirectory(dst);
            foreach (string file in Directory.GetFiles(src))
            {
                File.Copy(file, Path.Combine(dst, Path.GetFileName(file)), false);
            }
            foreach (string dir in Directory.GetDirectories(src))
            {
                CopyDirectory(dir, Path.Combine(dst, Path.GetFileName(dir)));
            }
        }

        private static void DeleteIfExists(string path)
        {
            if (File.Exists(path)) File.Delete(path);
        }

        // ---------- Small helpers ----------

        private static double Dist(SplitPoint a, SplitPoint b)
        {
            double dx = b.E - a.E;
            double dy = b.N - a.N;
            return Math.Sqrt((dx * dx) + (dy * dy));
        }

        private static double DistToSegment(SplitPoint p, SplitPoint a, SplitPoint b)
        {
            double dx = b.E - a.E;
            double dy = b.N - a.N;
            double len2 = (dx * dx) + (dy * dy);
            if (len2 < 1e-12) return Dist(p, a);
            double t = (((p.E - a.E) * dx) + ((p.N - a.N) * dy)) / len2;
            t = Math.Max(0, Math.Min(1, t));
            return Dist(p, new SplitPoint(a.E + (t * dx), a.N + (t * dy)));
        }

        // Panel without flicker for the map
        private class SplitCanvas : Panel
        {
            public SplitCanvas()
            {
                DoubleBuffered = true;
                ResizeRedraw = true;
            }
        }
    }
}
