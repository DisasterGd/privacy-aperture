using System.Drawing;
using System.Windows.Forms;

namespace PrivacyAperture
{
    internal sealed class SettingsGuideForm : Form
    {
        public SettingsGuideForm()
        {
            Text = "欢迎使用隐私光圈";
            ClientSize = new Size(540, 472);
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
            header.Height = 104;
            Controls.Add(header);

            Label title = new Label();
            title.Text = "三步开始使用";
            title.ForeColor = Color.White;
            title.Font = new Font("Microsoft YaHei UI", 18.0f, FontStyle.Bold, GraphicsUnit.Point);
            title.AutoSize = true;
            title.Location = new Point(24, 17);
            header.Controls.Add(title);

            Label subtitle = new Label();
            subtitle.Text = "这是首次启动应用时的一次性引导";
            subtitle.ForeColor = Color.FromArgb(185, 201, 222);
            subtitle.AutoSize = true;
            subtitle.Location = new Point(27, 58);
            header.Controls.Add(subtitle);

            AddStep(1, "日常保护", "Ctrl+Alt+B 开关保护。开启后，鼠标附近清晰，其余区域模糊。", 126);
            AddStep(2, "需要立即隐藏时", "Ctrl+Alt+F 按当前模糊和暗度全屏遮蔽；再次按下或点击、按键即可恢复光圈。", 205);
            AddStep(3, "短暂离席", "自动遮罩后，第一次点击或按键只用于恢复，不会传给底层应用。", 284);

            Label boundary = new Label();
            boundary.Text = "长时间离开或需要真正阻止他人操作时，请使用 Win+L 锁屏。";
            boundary.ForeColor = Color.FromArgb(72, 82, 96);
            boundary.Location = new Point(28, 371);
            boundary.Size = new Size(484, 24);
            Controls.Add(boundary);

            Button begin = new Button();
            begin.Text = "开始使用";
            begin.DialogResult = DialogResult.OK;
            begin.BackColor = Color.FromArgb(37, 99, 235);
            begin.ForeColor = Color.White;
            begin.FlatStyle = FlatStyle.Flat;
            begin.FlatAppearance.BorderSize = 0;
            begin.Size = new Size(110, 36);
            begin.Location = new Point(402, 416);
            Controls.Add(begin);

            AcceptButton = begin;
        }

        private void AddStep(int number, string titleText, string bodyText, int y)
        {
            Label badge = new Label();
            badge.Text = number.ToString();
            badge.TextAlign = ContentAlignment.MiddleCenter;
            badge.Font = new Font("Microsoft YaHei UI", 10.0f, FontStyle.Bold, GraphicsUnit.Point);
            badge.ForeColor = Color.White;
            badge.BackColor = Color.FromArgb(37, 99, 235);
            badge.Location = new Point(28, y + 3);
            badge.Size = new Size(30, 30);
            Controls.Add(badge);

            Label title = new Label();
            title.Text = titleText;
            title.Font = new Font("Microsoft YaHei UI", 10.0f, FontStyle.Bold, GraphicsUnit.Point);
            title.ForeColor = Color.FromArgb(25, 36, 52);
            title.AutoSize = true;
            title.Location = new Point(72, y);
            Controls.Add(title);

            Label body = new Label();
            body.Text = bodyText;
            body.ForeColor = Color.FromArgb(72, 82, 96);
            body.Location = new Point(72, y + 27);
            body.Size = new Size(440, 38);
            Controls.Add(body);
        }
    }
}
