using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace PrivacyAperture
{
    internal sealed class SettingsForm : Form
    {
        private sealed class SliderRow
        {
            public Label Label;
            public Label Value;
            public TrackBar Track;
            public string LongestValueText;
        }

        private readonly AppSettings original;
        private readonly AppSettings working;
        private readonly List<SliderRow> rows = new List<SliderRow>();
        private readonly TrackBar radiusTrack;
        private readonly TrackBar blurTrack;
        private readonly TrackBar dimTrack;
        private readonly TrackBar idleTrack;
        private readonly Label radiusValue;
        private readonly Label blurValue;
        private readonly Label dimValue;
        private readonly Label idleValue;
        private readonly Panel headerPanel;
        private readonly Label headerTitle;
        private readonly Label headerSubtitle;
        private readonly CheckBox autoShieldCheck;
        private readonly CheckBox startProtectedCheck;
        private readonly Panel notePanel;
        private readonly Label noteText;
        private readonly Label hotkeyStatus;
        private readonly Button cancelButton;
        private readonly Button saveButton;
        private bool accepted;

        public SettingsForm(AppSettings settings)
        {
            original = settings.Clone();
            working = settings.Clone();
            working.Normalize();

            Text = "隐私光圈设置";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterScreen;
            TopMost = true;
            BackColor = Color.FromArgb(245, 247, 250);
            Font = new Font("Microsoft YaHei UI", 9.0f, FontStyle.Regular, GraphicsUnit.Point);

            // All vertical positions are computed in OnLoad from measured text
            // and control sizes (see LayoutContent), so no label is clipped no
            // matter the monitor DPI or font metrics. Fixed pixel layout here
            // cannot survive 125%/150% display scaling.
            headerPanel = new Panel();
            headerPanel.BackColor = Color.FromArgb(20, 28, 41);
            headerPanel.Dock = DockStyle.Top;
            headerPanel.Height = 130;
            Controls.Add(headerPanel);

            headerTitle = new Label();
            headerTitle.Text = "隐私光圈";
            headerTitle.ForeColor = Color.White;
            headerTitle.Font = new Font("Microsoft YaHei UI", 18.0f, FontStyle.Bold, GraphicsUnit.Point);
            headerTitle.AutoSize = true;
            headerPanel.Controls.Add(headerTitle);

            headerSubtitle = new Label();
            headerSubtitle.Text = "让操作区域清晰，其余桌面保持模糊";
            headerSubtitle.ForeColor = Color.FromArgb(185, 201, 222);
            headerSubtitle.AutoSize = true;
            headerPanel.Controls.Add(headerSubtitle);

            radiusTrack = AddSlider("清晰范围", 70, 520, working.ClearRadius, 50, "520 px");
            radiusValue = rows[0].Value;
            blurTrack = AddSlider("模糊强度", 0, 30, working.BlurStrength, 3, "0 / 30（关闭）");
            blurValue = rows[1].Value;
            dimTrack = AddSlider("背景暗度", 0, 70, working.DimPercent, 10, "70%");
            dimValue = rows[2].Value;
            idleTrack = AddSlider("离席等待（分钟）", 1, 60, Math.Max(1, working.IdleSeconds / 30), 2, "0.5 分钟（30 秒）");
            idleValue = rows[3].Value;

            autoShieldCheck = new CheckBox();
            autoShieldCheck.Text = "离席后自动全屏遮罩（点击鼠标或按任意键恢复）";
            autoShieldCheck.Checked = working.AutoFullShield;
            autoShieldCheck.AutoSize = true;
            autoShieldCheck.CheckedChanged += SettingsChanged;
            Controls.Add(autoShieldCheck);

            startProtectedCheck = new CheckBox();
            startProtectedCheck.Text = "每次启动后立即开启保护";
            startProtectedCheck.Checked = working.StartProtected;
            startProtectedCheck.AutoSize = true;
            startProtectedCheck.CheckedChanged += SettingsChanged;
            Controls.Add(startProtectedCheck);

            notePanel = new Panel();
            notePanel.BackColor = Color.FromArgb(231, 238, 247);
            Controls.Add(notePanel);

            noteText = new Label();
            noteText.Text = "适合防止身边路人看到屏幕，不替代 Win+L。\r\n录屏、远程控制或管理员程序可能绕过视觉遮罩。";
            noteText.ForeColor = Color.FromArgb(45, 61, 82);
            noteText.AutoSize = true;
            notePanel.Controls.Add(noteText);

            hotkeyStatus = new Label();
            hotkeyStatus.Text = BuildHotkeyText();
            hotkeyStatus.ForeColor = Color.FromArgb(72, 82, 96);
            hotkeyStatus.AutoSize = true;
            Controls.Add(hotkeyStatus);

            cancelButton = new Button();
            cancelButton.Text = "取消";
            cancelButton.DialogResult = DialogResult.Cancel;
            Controls.Add(cancelButton);

            saveButton = new Button();
            saveButton.Text = "保存";
            saveButton.BackColor = Color.FromArgb(37, 99, 235);
            saveButton.ForeColor = Color.White;
            saveButton.FlatStyle = FlatStyle.Flat;
            saveButton.FlatAppearance.BorderSize = 0;
            saveButton.Click += SaveClicked;
            Controls.Add(saveButton);

            AcceptButton = saveButton;
            CancelButton = cancelButton;
            UpdateValues();
        }

        public event EventHandler PreviewChanged;

        public AppSettings ResultSettings
        {
            get { return working.Clone(); }
        }

        public void SetHotkeyStatus(bool protectionRegistered, bool shieldRegistered, string rendererError)
        {
            if (protectionRegistered && shieldRegistered && String.IsNullOrEmpty(rendererError))
            {
                hotkeyStatus.Text = BuildHotkeyText();
                hotkeyStatus.ForeColor = Color.FromArgb(43, 92, 70);
                return;
            }

            string status = "注意：";
            if (!protectionRegistered || !shieldRegistered)
            {
                status += "部分全局快捷键被其他程序占用。";
            }
            if (!String.IsNullOrEmpty(rendererError))
            {
                status += " GPU 渲染器异常。";
            }
            hotkeyStatus.Text = status;
            hotkeyStatus.ForeColor = Color.FromArgb(176, 72, 36);
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            LayoutContent();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!accepted && PreviewChanged != null)
            {
                CopySettings(original, working);
                PreviewChanged(this, EventArgs.Empty);
            }
            base.OnFormClosing(e);
        }

        // Positions every control from measured sizes at the monitor's real
        // DPI. Framework auto-scaling is deliberately not used: it did not
        // trigger on every machine, which left 96-DPI coordinates under
        // DPI-scaled fonts and clipped labels mid-glyph.
        private void LayoutContent()
        {
            float factor = GetDpiScale();

            headerTitle.Location = new Point(Scale(factor, 24), Scale(factor, 16));
            headerSubtitle.Location = new Point(Scale(factor, 27), headerTitle.Bottom + Scale(factor, 4));
            headerPanel.Height = headerSubtitle.Bottom + Scale(factor, 14);

            int labelX = Scale(factor, 28);
            int valueRight = Scale(factor, 514);
            int y = headerPanel.Height + Scale(factor, 18);

            foreach (SliderRow row in rows)
            {
                row.Label.Location = new Point(labelX, y);
                row.Track.Location = new Point(Scale(factor, 20), row.Label.Bottom + Scale(factor, 2));
                row.Track.Width = Scale(factor, 500);
                Size valueTextSize = TextRenderer.MeasureText(row.LongestValueText, row.Value.Font);
                row.Value.Width = valueTextSize.Width + Scale(factor, 14);
                row.Value.Height = Math.Max(valueTextSize.Height, row.Label.Height);
                row.Value.Left = valueRight - row.Value.Width;
                row.Value.Top = row.Label.Top;
                y = row.Track.Bottom + Scale(factor, 8);
            }

            autoShieldCheck.Location = new Point(labelX, y + Scale(factor, 4));
            startProtectedCheck.Location = new Point(labelX, autoShieldCheck.Bottom + Scale(factor, 6));

            y = startProtectedCheck.Bottom + Scale(factor, 16);
            notePanel.Location = new Point(Scale(factor, 24), y);
            noteText.Location = new Point(Scale(factor, 12), Scale(factor, 10));
            notePanel.Size = new Size(Scale(factor, 492), noteText.Height + Scale(factor, 20));

            y = notePanel.Bottom + Scale(factor, 12);
            hotkeyStatus.Location = new Point(Scale(factor, 27), y);

            y = hotkeyStatus.Bottom + Scale(factor, 18);
            cancelButton.Size = new Size(Scale(factor, 92), Scale(factor, 34));
            saveButton.Size = new Size(Scale(factor, 92), Scale(factor, 34));
            saveButton.Location = new Point(valueRight - saveButton.Width, y);
            cancelButton.Location = new Point(saveButton.Left - Scale(factor, 10) - cancelButton.Width, y);

            ClientSize = new Size(Scale(factor, 540), y + saveButton.Height + Scale(factor, 16));
            Rectangle workArea = Screen.FromControl(this).WorkingArea;
            Location = new Point(
                workArea.Left + (workArea.Width - Width) / 2,
                workArea.Top + Math.Max(0, (workArea.Height - Height) / 2));
        }

        private float GetDpiScale()
        {
            try
            {
                using (Graphics graphics = Graphics.FromHwnd(Handle))
                {
                    return graphics.DpiX / 96f;
                }
            }
            catch (Exception)
            {
                return DeviceDpi / 96f;
            }
        }

        private static int Scale(float factor, int value)
        {
            return (int)Math.Round(value * factor);
        }

        private TrackBar AddSlider(string labelText, int minimum, int maximum, int value, int tick, string longestValueText)
        {
            SliderRow row = new SliderRow();

            row.Label = new Label();
            row.Label.Text = labelText;
            row.Label.AutoSize = true;
            Controls.Add(row.Label);

            row.Value = new Label();
            row.Value.TextAlign = ContentAlignment.MiddleRight;
            row.Value.ForeColor = Color.FromArgb(37, 99, 235);
            Controls.Add(row.Value);

            row.Track = new TrackBar();
            row.Track.Minimum = minimum;
            row.Track.Maximum = maximum;
            row.Track.Value = Math.Max(minimum, Math.Min(maximum, value));
            row.Track.TickFrequency = tick;
            row.Track.SmallChange = 1;
            row.Track.LargeChange = Math.Max(1, tick);
            row.Track.ValueChanged += SettingsChanged;
            Controls.Add(row.Track);

            row.LongestValueText = longestValueText;
            rows.Add(row);
            return row.Track;
        }

        private void SettingsChanged(object sender, EventArgs e)
        {
            working.ClearRadius = radiusTrack.Value;
            working.BlurStrength = blurTrack.Value;
            working.DimPercent = dimTrack.Value;
            working.IdleSeconds = idleTrack.Value * 30;
            working.AutoFullShield = autoShieldCheck.Checked;
            working.StartProtected = startProtectedCheck.Checked;
            UpdateValues();
            if (PreviewChanged != null)
            {
                PreviewChanged(this, EventArgs.Empty);
            }
        }

        private void UpdateValues()
        {
            radiusValue.Text = working.ClearRadius + " px";
            blurValue.Text = working.BlurStrength == 0
                ? "0 / 30（关闭）"
                : working.BlurStrength + " / 30";
            dimValue.Text = working.DimPercent + "%";
            idleValue.Text = FormatIdleUnits(idleTrack.Value);
        }

        private static string BuildHotkeyText()
        {
            return "快捷键：" + HotkeyWindow.ProtectionHotkeyDisplay + " 开关保护\r\n" +
                   HotkeyWindow.ShieldHotkeyDisplay + " 按当前配置全遮蔽";
        }

        private void SaveClicked(object sender, EventArgs e)
        {
            SettingsChanged(sender, e);
            working.Normalize();
            accepted = true;
            DialogResult = DialogResult.OK;
            Close();
        }

        private static string FormatIdleUnits(int halfMinutes)
        {
            if (halfMinutes == 1)
            {
                return "0.5 分钟（30 秒）";
            }
            if (halfMinutes % 2 == 0)
            {
                return (halfMinutes / 2) + " 分钟";
            }
            return (halfMinutes / 2) + ".5 分钟";
        }

        private static void CopySettings(AppSettings source, AppSettings target)
        {
            target.ClearRadius = source.ClearRadius;
            target.BlurStrength = source.BlurStrength;
            target.DimPercent = source.DimPercent;
            target.IdleSeconds = source.IdleSeconds;
            target.AutoFullShield = source.AutoFullShield;
            target.StartProtected = source.StartProtected;
            target.HasSeenStartupGuide = source.HasSeenStartupGuide;
        }
    }
}
