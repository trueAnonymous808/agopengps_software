using AgOpenGPS.Navigation;
using System;
using System.Drawing;
using System.Windows.Forms;

namespace AgOpenGPS.Forms.Navigation
{
    // The navigation menu (top bar button, no field open): where to go - a saved field, an address or a point on the
    // map -, stopping the guidance, and the stored road map with its download.
    public class FormNavMenu : Form
    {
        private readonly FormGPS mf;
        private readonly Label lblRoads;
        private readonly Button btnDownload;
        private string downloadError;   // stays on screen until the next download
        private readonly Timer refresh = new Timer { Interval = 500 };

        public FormNavMenu(FormGPS mf)
        {
            this.mf = mf;
            Text = NavUi.Tr("Navigation");
            FormBorderStyle = FormBorderStyle.FixedToolWindow;
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            ClientSize = new Size(560, 486);
            BackColor = NavUi.WindowBack;
            Font = new Font("Segoe UI Semibold", 13f);

            const int edge = 16, gap = 10;
            int w = (560 - 2 * edge - 2 * gap) / 3;
            Button field = NavUi.Tile(NavUi.Tr("Saved field"), edge, edge, w, 110);
            Button address = NavUi.Tile(NavUi.Tr("Address"), edge + w + gap, edge, w, 110);
            Button point = NavUi.Tile(NavUi.Tr("Point on the map"), edge + 2 * (w + gap), edge, w, 110);
            // the map under the route: the street map or the satellite picture (both sharp near the tractor)
            int half = (560 - 2 * edge - gap) / 2;
            string chosen = NavMapRules.NormalizeSource(Properties.Settings.Default.setNavMap_NavigationSource);
            RadioButton streetMap = MapChoice("OpenStreetMap", NavMapRules.OpenStreetMap, chosen, edge, 136, half);
            RadioButton satellite = MapChoice(NavUi.Tr("Satellite") + " (Bing)", NavMapRules.BingSatellite, chosen, edge + half + gap, 136, half);

            Button stop = NavUi.Accent(NavUi.Tile(NavUi.Tr("Stop navigation"), edge, 202, 560 - 2 * edge, 64),
                Color.FromArgb(255, 235, 238), Color.FromArgb(229, 57, 53));
            stop.Enabled = mf.IsNavigating;

            var roadIcon = new PictureBox
            {
                Image = NavIcons.Road(36),
                Location = new Point(edge, 300),
                Size = new Size(36, 36),
                BackColor = Color.Transparent
            };
            lblRoads = new Label
            {
                Location = new Point(edge + 46, 288),
                Size = new Size(560 - 2 * edge - 46, 60),
                Font = new Font("Segoe UI", 12f),
                TextAlign = ContentAlignment.MiddleLeft
            };
            btnDownload = NavUi.Tile(NavUi.Tr("Download road map"), edge, 356, 560 - 2 * edge, 64, 13f);
            Button close = NavUi.Tile("", 560 - edge - 96, 428, 96, 50);
            close.Image = Properties.Resources.Cancel64;
            close.FlatAppearance.BorderSize = 0;
            close.BackColor = NavUi.WindowBack;
            close.DialogResult = DialogResult.Cancel;
            CancelButton = close;

            field.Click += (s, e) => Choose(FormNavPickers.PickField(this, mf));
            address.Click += (s, e) => Choose(FormNavPickers.PickAddress(this, mf));
            point.Click += (s, e) => Choose(FormNavPickers.PickPoint(this, mf));
            stop.Click += (s, e) => { mf.StopNavigation(); Close(); };
            btnDownload.Click += (s, e) => Download();

            // the autosteer switch and, beside it, how far right or left of the middle of the road it drives
            const int offsetWidth = 120;
            CheckBox steer = RouteSteerSwitch(edge, 428, 560 - 2 * edge - 96 - offsetWidth - 2 * gap);
            Button offset = NavUi.Tile(NavUi.Tr("Offset"), edge + steer.Width + gap, 428, offsetWidth, 50, 12f);
            offset.Click += (s, e) => FormSteerOffset.Show(this, mf);

            // the icons: above the text on the big tiles, before it on the others
            WithIcon(field, NavIcons.SavedField(44), true);
            WithIcon(address, NavIcons.Address(44), true);
            WithIcon(point, NavIcons.PointOnMap(44), true);
            WithIcon(streetMap, NavIcons.StreetMap(30), false);
            WithIcon(satellite, NavIcons.Satellite(30), false);
            WithIcon(stop, NavIcons.Stop(34), false);
            WithIcon(btnDownload, NavIcons.Download(34), false);
            WithIcon(steer, NavIcons.SteeringWheel(28), false);
            WithIcon(offset, NavIcons.Offset(26), false);

            Controls.AddRange(new Control[] { field, address, point, streetMap, satellite, stop, roadIcon, lblRoads, btnDownload, steer, offset, close });
            refresh.Tick += (s, e) => ShowRoadStatus();
            refresh.Start();
            ShowRoadStatus();
        }

        // an icon with the text, the two centred together: the icon above (big tiles) or before the text
        private static void WithIcon(ButtonBase b, Image icon, bool above)
        {
            b.Image = icon;
            b.ImageAlign = ContentAlignment.MiddleCenter;
            b.TextAlign = ContentAlignment.MiddleCenter;
            b.TextImageRelation = above ? TextImageRelation.ImageAboveText : TextImageRelation.ImageBeforeText;
        }

        // one of the two map switches: looks like a tile, green while chosen; the choice is saved and shown at once
        private RadioButton MapChoice(string text, string source, string chosen, int x, int y, int width)
        {
            var b = new RadioButton
            {
                Appearance = Appearance.Button,
                Text = text,
                Location = new Point(x, y),
                Size = new Size(width, 56),
                FlatStyle = FlatStyle.Flat,
                TextAlign = ContentAlignment.MiddleCenter,
                Font = new Font("Segoe UI Semibold", 13f),
                BackColor = Color.FromArgb(246, 248, 251),
                UseVisualStyleBackColor = false,
                Checked = source == chosen
            };
            b.FlatAppearance.BorderColor = Color.FromArgb(205, 211, 220);
            b.FlatAppearance.CheckedBackColor = Color.FromArgb(197, 225, 165);
            b.CheckedChanged += (s, e) =>
            {
                if (((RadioButton)s).Checked) mf.SetNavigationMapSource(source);
            };
            return b;
        }

        // EXPERIMENTAL: lets the autosteer module steer along the route; only while navigating, asked every time
        private CheckBox RouteSteerSwitch(int x, int y, int width)
        {
            var b = new CheckBox
            {
                Appearance = Appearance.Button,
                Text = NavUi.Tr("Autosteer on the route (experimental)"),
                Location = new Point(x, y),
                Size = new Size(width, 50),
                FlatStyle = FlatStyle.Flat,
                TextAlign = ContentAlignment.MiddleCenter,
                Font = new Font("Segoe UI Semibold", 10f),
                BackColor = Color.FromArgb(246, 248, 251),
                UseVisualStyleBackColor = false,
                Checked = mf.RouteSteerArmed,
                Enabled = mf.IsNavigating
            };
            b.FlatAppearance.BorderColor = Color.FromArgb(205, 211, 220);
            b.FlatAppearance.CheckedBackColor = Color.FromArgb(255, 224, 130);
            bool settingBack = false;
            b.CheckedChanged += (s, e) =>
            {
                if (settingBack) return;
                if (!b.Checked) { mf.SetRouteSteer(false); return; }
                DialogResult answer = FormDialog.ShowQuestion(NavUi.Tr("Autosteer on the route (experimental)"),
                    NavUi.Tr("Experimental. It steers along the route in the right-hand lane, up to 15 km/h, and stops before the destination. " +
                             "The map is only accurate to a few metres and it does not see traffic: speed and brakes stay with you, keep watching the road and take the wheel at any time. Turn it on?"));
                if (answer == DialogResult.OK) mf.SetRouteSteer(true);
                if (!mf.RouteSteerArmed)
                {
                    settingBack = true;
                    b.Checked = false;
                    settingBack = false;
                }
            };
            return b;
        }

        private void Choose(Destination destination)
        {
            if (destination == null) return;
            Close();
            mf.StartNavigation(destination);
        }

        private void Download()
        {
            if (!mf.isFirstFixPositionSet) return;
            downloadError = null;
            mf.DownloadRoadMap(mf.AppModel.CurrentLatLon.Latitude, mf.AppModel.CurrentLatLon.Longitude, FormGPS.RoadMapRadiusKm, (ok, message) =>
            {
                if (!ok) downloadError = message;
                ShowRoadStatus();
            });
            ShowRoadStatus();
        }

        private void ShowRoadStatus()
        {
            if (IsDisposed) return;
            string status = mf.RoadDownloadStatus;
            btnDownload.Enabled = status == null && mf.isFirstFixPositionSet;
            if (status != null) { lblRoads.Text = status; return; }
            if (!string.IsNullOrEmpty(downloadError)) { lblRoads.Text = downloadError; return; }
            RoadNetwork net = mf.Roads;
            if (net == null) { lblRoads.Text = NavUi.Tr("No road map yet"); return; }
            bool here = mf.isFirstFixPositionSet && net.Covers(mf.AppModel.CurrentLatLon.Latitude, mf.AppModel.CurrentLatLon.Longitude);
            lblRoads.Text = NavUi.Tr("Road map") + ": " + net.RadiusKm.ToString("0") + " km" + (here ? " ✔" : " ✖");
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) refresh.Dispose();
            base.Dispose(disposing);
        }
    }
}
