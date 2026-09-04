using System;
using System.Drawing;
using System.Windows.Forms;

namespace PrivacyAperture
{
    internal sealed class SettingsForm : Form
    {
        private readonly AppSettings original;
        private readonly AppSettings working;
        private readonly TrackBar radiusTrack;
        private readonly TrackBar blurTrack;
        private readonly TrackBar dimTrack;
        private readonly TrackBar idleTrack;
        private readonly Label radiusValue;
        private readonly Label blurValue;
        private readonly Label dimValue;
        private readonly Label idleValue;
        private readonly CheckBox autoShieldCheck;
        private readonly CheckBox startProtectedCheck;
        private readonly Label hotkeyStatus;
        private bool accepted;

        public SettingsForm(AppSettings settings)
        {
            original = settings.Clone();
            working = settings.Clone();
            working.Normalize();

            Text = "隐私光圈设置";
            ClientSize = new Size(540, 645);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterScreen;
            TopMost = true;
            BackColor = Color.FromArgb(245, 247, 250);
            Font = new Font("Microsoft YaHei UI", 9.0f, FontStyle.Regular, GraphicsUnit.Point);

            Panel header = new Panel();
            header.BackColor = Color.FromArgb(20, 28, 41);
            header.Dock = DockStyle.Top;
            header.Height = 88;
            Controls.Add(header);

            Label title = new Label();
            title.Text = "隐私光圈";
            title.ForeColor = Color.White;
            title.Font = new Font("Microsoft YaHei UI", 18.0f, FontStyle.Bold, GraphicsUnit.Point);
            title.AutoSize = true;
            title.Location = new Point(24, 16);
            header.Controls.Add(title);

            Label subtitle = new Label();
            subtitle.Text = "让操作区域清晰，其余桌面保持模糊";
            subtitle.ForeColor = Color.FromArgb(185, 201, 222);
            subtitle.AutoSize = true;
            subtitle.Location = new Point(27, 55);
            header.Controls.Add(subtitle);

            int y = 108;
            radiusTrack = AddSlider("清晰范围", 70, 520, working.ClearRadius, 50, ref y, out radiusValue);
            blurTrack = AddSlider("模糊强度", 0, 30, working.BlurStrength, 3, ref y, out blurValue);
            dimTrack = AddSlider("背景暗度", 0, 70, working.DimPercent, 10, ref y, out dimValue);
            idleTrack = AddSlider(
                "离席等待（分钟）",
                1,
                60,
                Math.Max(1, working.IdleSeconds / 30),
                2,
                ref y,
                out idleValue);

            autoShieldCheck = new CheckBox();
            autoShieldCheck.Text = "离席后自动全屏遮罩（点击鼠标或按任意键恢复）";
            autoShieldCheck.Checked = working.AutoFullShield;
            autoShieldCheck.AutoSize = true;
            autoShieldCheck.Location = new Point(28, y + 2);
            autoShieldCheck.CheckedChanged += SettingsChanged;
            Controls.Add(autoShieldCheck);

            startProtectedCheck = new CheckBox();
            startProtectedCheck.Text = "每次启动后立即开启保护";
            startProtectedCheck.Checked = working.StartProtected;
            startProtectedCheck.AutoSize = true;
            startProtectedCheck.Location = new Point(28, y + 31);
            startProtectedCheck.CheckedChanged += SettingsChanged;
            Controls.Add(startProtectedCheck);

            Panel note = new Panel();
            note.BackColor = Color.FromArgb(231, 238, 247);
            note.Location = new Point(24, y + 67);
            note.Size = new Size(492, 65);
            Controls.Add(note);

            Label noteText = new Label();
            noteText.Text = "适合防止身边路人看到屏幕，不替代 Win+L。\r\n录屏、远程控制或管理员程序可能绕过视觉遮罩。";
            noteText.ForeColor = Color.FromArgb(45, 61, 82);
            noteText.Location = new Point(12, 10);
            noteText.Size = new Size(468, 45);
            note.Controls.Add(noteText);

            hotkeyStatus = new Label();
            hotkeyStatus.Text = "快捷键：Ctrl+Alt+B 开关保护　Ctrl+Alt+F 按当前配置全遮蔽";
            hotkeyStatus.ForeColor = Color.FromArgb(72, 82, 96);
            hotkeyStatus.Location = new Point(27, y + 143);
            hotkeyStatus.Size = new Size(490, 24);
            Controls.Add(hotkeyStatus);

            Button cancel = new Button();
            cancel.Text = "取消";
            cancel.DialogResult = DialogResult.Cancel;
            cancel.Size = new Size(92, 34);
            cancel.Location = new Point(323, 595);
            Controls.Add(cancel);

            Button save = new Button();
            save.Text = "保存";
            save.BackColor = Color.FromArgb(37, 99, 235);
            save.ForeColor = Color.White;
            save.FlatStyle = FlatStyle.Flat;
            save.FlatAppearance.BorderSize = 0;
            save.Size = new Size(92, 34);
            save.Location = new Point(424, 595);
            save.Click += SaveClicked;
            Controls.Add(save);

            AcceptButton = save;
            CancelButton = cancel;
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
                hotkeyStatus.Text = "快捷键：Ctrl+Alt+B 开关保护　Ctrl+Alt+F 按当前配置全遮蔽";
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

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!accepted && PreviewChanged != null)
            {
                CopySettings(original, working);
                PreviewChanged(this, EventArgs.Empty);
            }
            base.OnFormClosing(e);
        }

        private TrackBar AddSlider(string labelText, int minimum, int maximum, int value, int tick, ref int y, out Label valueLabel)
        {
            Label label = new Label();
            label.Text = labelText;
            label.AutoSize = true;
            label.Location = new Point(28, y);
            Controls.Add(label);

            valueLabel = new Label();
            valueLabel.TextAlign = ContentAlignment.MiddleRight;
            valueLabel.ForeColor = Color.FromArgb(37, 99, 235);
            valueLabel.Location = new Point(384, y - 2);
            valueLabel.Size = new Size(130, 22);
            Controls.Add(valueLabel);

            TrackBar track = new TrackBar();
            track.Minimum = minimum;
            track.Maximum = maximum;
            track.Value = Math.Max(minimum, Math.Min(maximum, value));
            track.TickFrequency = tick;
            track.SmallChange = 1;
            track.LargeChange = Math.Max(1, tick);
            track.Location = new Point(20, y + 18);
            track.Size = new Size(500, 42);
            track.ValueChanged += SettingsChanged;
            Controls.Add(track);
            y += 75;
            return track;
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
