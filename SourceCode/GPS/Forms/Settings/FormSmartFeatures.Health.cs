using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace AgOpenGPS
{
    // The Tractor check page: each part of the steering with a coloured dot, its figure and what to do about it.
    public partial class FormSmartFeatures
    {
        private static readonly int HealthRows = Enum.GetValues(typeof(HealthCheck)).Length;
        private readonly Label[] healthDot = new Label[HealthRows], healthName = new Label[HealthRows], healthDetail = new Label[HealthRows], healthAdvice = new Label[HealthRows];
        private CheckBox healthSwitch;

        private void BuildHealthPage(Panel page, int colW)
        {
            page.AutoScroll = false;
            const int Top = 88, RowH = 53;
            Panel card = Card(page, 0, 0, colW, Top + HealthRows * RowH + 6, SmartIcons.Motor(), Tr("Tractor check"));
            Label text = Lbl(10, 36, colW - SwitchW - 28, 48, 9f, false);
            text.Text = Tr("Watches the steering's parts while you work. It changes nothing; switched on, a message tells when something looks wrong.");
            text.ForeColor = Color.Gray;
            healthSwitch = HelperSwitch(colW - SwitchW - 10, 36, mf.TractorCheckOn, on =>
            {
                mf.SetTractorCheck(on);
                ShowState();
            });
            card.Controls.AddRange(new Control[] { text, healthSwitch });
            for (int i = 0; i < HealthRows; i++)
            {
                int y = Top + i * RowH;
                healthDot[i] = new Label { Location = new Point(10, y), Size = new Size(20, 24), Text = "●", Font = new Font("Segoe UI", 12f), TextAlign = ContentAlignment.MiddleLeft };
                healthName[i] = Lbl(32, y + 2, 270, 20, 9f, true);
                healthName[i].AutoEllipsis = true;
                healthDetail[i] = Lbl(306, y + 2, colW - 314, 20, 9f, false);
                healthDetail[i].AutoEllipsis = true;
                healthAdvice[i] = Lbl(32, y + 21, colW - 42, 32, 8.5f, false);
                card.Controls.AddRange(new Control[] { healthDot[i], healthName[i], healthDetail[i], healthAdvice[i] });
            }
        }

        private void ShowHealth()
        {
            if (healthSwitch == null) return;
            healthSwitch.Text = mf.TractorCheckOn ? Tr("On") : Tr("Off");
            if (mf.timerSim.Enabled)
            {
                for (int i = 0; i < HealthRows; i++) ShowHealthRow(i, FormGPS.HealthName((HealthCheck)i), Tr("simulator"), "", Color.Silver);
                return;
            }
            List<HealthItem> items = mf.TractorHealthItems();
            for (int i = 0; i < HealthRows && i < items.Count; i++)
            {
                HealthItem it = items[i];
                Color c = it.State == SetupItem.Ok ? Color.ForestGreen : it.State == SetupItem.Attention ? Color.DarkOrange
                    : it.State == SetupItem.Problem ? Color.Firebrick : Color.Silver;
                ShowHealthRow(i, FormGPS.HealthName(it.Check), FormGPS.HealthDetail(it), it.Advice.Length == 0 ? "" : Tr(it.Advice), c);
            }
        }

        private void ShowHealthRow(int i, string name, string detail, string advice, Color c)
        {
            if (healthDot[i].ForeColor.ToArgb() != c.ToArgb()) healthDot[i].ForeColor = c;
            if (healthName[i].Text != name) healthName[i].Text = name;
            if (healthDetail[i].Text != detail) healthDetail[i].Text = detail;
            if (healthAdvice[i].Text != advice) healthAdvice[i].Text = advice;
        }
    }
}
