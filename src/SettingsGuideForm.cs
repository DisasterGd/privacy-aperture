using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace PrivacyAperture
{
    internal sealed class SettingsGuideForm : Form
    {
        private sealed class GuideStep
        {
            public Label Badge;
            public Label Title;
            public Label Body;
        }

        private readonly List<GuideStep> steps = new List<GuideStep>();
        private readonly Panel headerPanel;
        private readonly Label headerTitle;
        private readonly Label headerSubtitle;
        private readonly Label boundary;
        private readonly Button beginButton;

        public SettingsGuideForm()
        {
            Text = "欢迎使用隐私光圈";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterScreen;
            TopMost = true;
            BackColor = Color.FromArgb(245, 247, 250);
            Font = new Font("Microsoft YaHei UI", 9.0f, FontStyle.Regular, GraphicsUnit.Point);

            // Same measured layout approach as SettingsForm: everything is
            // positioned in OnLoad from real sizes, so nothing clips on
            // 125%/150% display scaling.
            headerPanel = new Panel();
            headerPanel.BackColor = Color.FromArgb(20, 28, 41);
            headerPanel.Dock = DockStyle.Top;
            headerPanel.Height = 130;
            Controls.Add(headerPanel);

            headerTitle = new Label();
            headerTitle.Text = "三步开始使用";
            headerTitle.ForeColor = Color.White;
            headerTitle.Font = new Font("Microsoft YaHei UI", 18.0f, FontStyle.Bold, GraphicsUnit.Point);
            headerTitle.AutoSize = true;
            headerPanel.Controls.Add(headerTitle);

            headerSubtitle = new Label();
            headerSubtitle.Text = "这是首次启动应用时的一次性引导";
            headerSubtitle.ForeColor = Color.FromArgb(185, 201, 222);
            headerSubtitle.AutoSize = true;
            headerPanel.Controls.Add(headerSubtitle);

            AddStep(1, "日常保护", HotkeyWindow.ProtectionHotkeyDisplay + " 开关保护。开启后，鼠标附近清晰，其余区域模糊。");
            AddStep(2, "需要立即隐藏时", HotkeyWindow.ShieldHotkeyDisplay + " 按当前模糊和暗度全屏遮蔽；再次按下或点击、按键即可恢复光圈。");
            AddStep(3, "短暂离席", "自动遮罩后，第一次点击或按键只用于恢复，不会传给底层应用。");

            boundary = new Label();
            boundary.Text = "长时间离开或需要真正阻止他人操作时，请使用 Win+L 锁屏。";
            boundary.ForeColor = Color.FromArgb(72, 82, 96);
            boundary.AutoSize = true;
            Controls.Add(boundary);

            beginButton = new Button();
            beginButton.Text = "开始使用";
            beginButton.DialogResult = DialogResult.OK;
            beginButton.BackColor = Color.FromArgb(37, 99, 235);
            beginButton.ForeColor = Color.White;
            beginButton.FlatStyle = FlatStyle.Flat;
            beginButton.FlatAppearance.BorderSize = 0;
            Controls.Add(beginButton);

            AcceptButton = beginButton;
        }

        private void AddStep(int number, string titleText, string bodyText)
        {
            GuideStep step = new GuideStep();

            step.Badge = new Label();
            step.Badge.Text = number.ToString();
            step.Badge.TextAlign = ContentAlignment.MiddleCenter;
            step.Badge.Font = new Font("Microsoft YaHei UI", 10.0f, FontStyle.Bold, GraphicsUnit.Point);
            step.Badge.ForeColor = Color.White;
            step.Badge.BackColor = Color.FromArgb(37, 99, 235);
            Controls.Add(step.Badge);

            step.Title = new Label();
            step.Title.Text = titleText;
            step.Title.Font = new Font("Microsoft YaHei UI", 10.0f, FontStyle.Bold, GraphicsUnit.Point);
            step.Title.ForeColor = Color.FromArgb(25, 36, 52);
            step.Title.AutoSize = true;
            Controls.Add(step.Title);

            step.Body = new Label();
            step.Body.Text = bodyText;
            step.Body.ForeColor = Color.FromArgb(72, 82, 96);
            step.Body.AutoSize = true;
            Controls.Add(step.Body);

            steps.Add(step);
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            LayoutContent();
        }

        private void LayoutContent()
        {
            float factor = GetDpiScale();

            headerTitle.Location = new Point(Scale(factor, 24), Scale(factor, 17));
            headerSubtitle.Location = new Point(Scale(factor, 27), headerTitle.Bottom + Scale(factor, 4));
            headerPanel.Height = headerSubtitle.Bottom + Scale(factor, 14);

            int y = headerPanel.Height + Scale(factor, 22);
            foreach (GuideStep step in steps)
            {
                step.Badge.Size = new Size(Scale(factor, 30), Scale(factor, 30));
                step.Badge.Location = new Point(Scale(factor, 28), y + Scale(factor, 2));
                step.Title.Location = new Point(Scale(factor, 72), y + Scale(factor, 2));
                step.Body.Location = new Point(Scale(factor, 72), step.Title.Bottom + Scale(factor, 5));
                y = Math.Max(step.Body.Bottom, step.Badge.Bottom) + Scale(factor, 20);
            }

            boundary.Location = new Point(Scale(factor, 28), y);
            y = boundary.Bottom + Scale(factor, 22);

            beginButton.Size = new Size(Scale(factor, 110), Scale(factor, 36));
            beginButton.Location = new Point(Scale(factor, 514) - beginButton.Width, y);

            ClientSize = new Size(Scale(factor, 540), y + beginButton.Height + Scale(factor, 20));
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
    }
}
