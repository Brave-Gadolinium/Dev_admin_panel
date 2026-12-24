using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace Pult
{
    internal sealed class LogForm : Form
    {
        private readonly string _logPath;
        private readonly Label _subtitle;
        private readonly Panel _console;
        private readonly TextBox _output;
        private readonly RoundedButton _refreshButton;
        private readonly RoundedButton _folderButton;
        private readonly RoundedButton _closeButton;
        private readonly Timer _timer;
        private string _lastText = null;

        public LogForm(ProgramProfile profile, string logPath)
        {
            _logPath = logPath;
            AutoScaleDimensions = new SizeF(96f, 96f);
            AutoScaleMode = AutoScaleMode.Dpi;
            BackColor = Color.White;
            ClientSize = new Size(900, 604);
            MinimumSize = new Size(700, 480);
            StartPosition = FormStartPosition.CenterParent;
            ShowIcon = false;
            ShowInTaskbar = false;
            Text = "Журнал — " + profile.Name;
            KeyPreview = true;

            Label title = UILabel.Make("Журнал программы", Theme.Semi(17f), Theme.Ink);
            title.Location = new Point(24, 20);
            Controls.Add(title);

            Label name = UILabel.Make(profile.Name, Theme.Regular(9.5f), Theme.Text);
            name.Location = new Point(25, 55);
            Controls.Add(name);

            _subtitle = new Label();
            _subtitle.Text = logPath;
            _subtitle.Font = Theme.Regular(8.5f);
            _subtitle.ForeColor = Theme.Subtle;
            _subtitle.AutoEllipsis = true;
            _subtitle.UseMnemonic = false;
            _subtitle.BackColor = Color.Transparent;
            _subtitle.Location = new Point(24, 78);
            Controls.Add(_subtitle);

            _console = new Panel();
            _console.BackColor = Color.FromArgb(15, 23, 42);
            _console.Padding = new Padding(14);
            _output = new TextBox();
            _output.Multiline = true;
            _output.ReadOnly = true;
            _output.BorderStyle = BorderStyle.None;
            _output.BackColor = Color.FromArgb(15, 23, 42);
            _output.ForeColor = Color.FromArgb(218, 227, 240);
            _output.Font = new Font("Consolas", 9.5f, FontStyle.Regular, GraphicsUnit.Point);
            _output.ScrollBars = ScrollBars.Vertical;
            _output.WordWrap = true;
            _output.Dock = DockStyle.Fill;
            _output.TabStop = true;
            _output.AccessibleName = "Журнал программы";
            _console.Controls.Add(_output);
            Controls.Add(_console);

            _refreshButton = new RoundedButton();
            _refreshButton.Text = "Обновить";
            _refreshButton.Icon = IconKind.Refresh;
            _refreshButton.IconSize = 14f;
            _refreshButton.Font = Theme.Semi(9f);
            _refreshButton.FillColor = Theme.Accent;
            _refreshButton.HoverColor = Theme.Darken(Theme.Accent, 0.09f);
            _refreshButton.PressedColor = Theme.Darken(Theme.Accent, 0.17f);
            _refreshButton.BorderColor = Color.Empty;
            _refreshButton.ForeColor = Color.White;
            _refreshButton.CornerRadius = 10;
            _refreshButton.Click += delegate { Reload(true); };
            Controls.Add(_refreshButton);

            _folderButton = new RoundedButton();
            _folderButton.Text = "Открыть папку с журналом";
            _folderButton.Icon = IconKind.Folder;
            _folderButton.IconSize = 14f;
            _folderButton.IconGap = 6f;
            _folderButton.Font = Theme.Semi(9f);
            _folderButton.FillColor = Color.FromArgb(244, 246, 250);
            _folderButton.HoverColor = Color.FromArgb(235, 239, 246);
            _folderButton.PressedColor = Color.FromArgb(226, 231, 241);
            _folderButton.BorderColor = Theme.Border;
            _folderButton.ForeColor = Theme.Text;
            _folderButton.CornerRadius = 10;
            _folderButton.Click += delegate { OpenFolder(); };
            Controls.Add(_folderButton);

            _closeButton = new RoundedButton();
            _closeButton.Text = "Закрыть";
            _closeButton.Font = Theme.Semi(9f);
            _closeButton.FillColor = Color.White;
            _closeButton.HoverColor = Color.FromArgb(245, 247, 251);
            _closeButton.PressedColor = Color.FromArgb(235, 239, 246);
            _closeButton.BorderColor = Theme.Border;
            _closeButton.ForeColor = Theme.Text;
            _closeButton.CornerRadius = 10;
            _closeButton.DialogResult = DialogResult.Cancel;
            Controls.Add(_closeButton);

            _timer = new Timer();
            _timer.Interval = 1000;
            _timer.Tick += delegate { Reload(false); };

            Resize += delegate { LayoutChildren(); };
            Shown += delegate
            {
                LayoutChildren();
                Reload(true);
                _timer.Start();
            };
            FormClosed += delegate { _timer.Stop(); };
            _output.HandleCreated += delegate
            {
                // Тёмная полоса прокрутки не обязательна: главное — читаемый текст.
            };
        }

        private void LayoutChildren()
        {
            int w = ClientSize.Width;
            int h = ClientSize.Height;
            _subtitle.SetBounds(24, 78, Math.Max(100, w - 48), 20);
            _console.SetBounds(24, 106, Math.Max(200, w - 48), Math.Max(120, h - 106 - 70));
            int buttonsY = h - 54;
            _refreshButton.SetBounds(24, buttonsY, 116, 38);
            _folderButton.SetBounds(150, buttonsY, 222, 38);
            _closeButton.SetBounds(w - 24 - 104, buttonsY, 104, 38);
        }

        private void Reload(bool force)
        {
            string text;
            if (!File.Exists(_logPath))
            {
                text = "Журнал пока пуст.\r\nЗапустите программу — её вывод и сообщения панели появятся здесь.";
            }
            else
            {
                try
                {
                    using (FileStream stream = new FileStream(_logPath, FileMode.Open, FileAccess.Read,
                        FileShare.ReadWrite | FileShare.Delete))
                    {
                        long length = stream.Length;
                        int count = (int)Math.Min(length, 65536L);
                        if (count <= 0)
                        {
                            text = "Журнал пока пуст.";
                        }
                        else
                        {
                            stream.Seek(-count, SeekOrigin.End);
                            byte[] buffer = new byte[count];
                            int read = 0;
                            while (read < count)
                            {
                                int n = stream.Read(buffer, read, count - read);
                                if (n <= 0) break;
                                read += n;
                            }
                            text = Encoding.UTF8.GetString(buffer, 0, read).Replace('\0', ' ');
                            if (length > count)
                            {
                                text = "… показаны последние строки журнала …\r\n" + text;
                            }
                        }
                    }
                    if (text.Length > 30000)
                    {
                        text = text.Substring(text.Length - 30000);
                    }
                }
                catch (Exception ex)
                {
                    text = "Не удалось прочитать журнал: " + ex.Message;
                }
            }

            if (!force && _lastText == text)
            {
                return;
            }
            _lastText = text;
            _output.Text = text;
            _output.SelectionStart = _output.TextLength;
            _output.ScrollToCaret();
        }

        private void OpenFolder()
        {
            try
            {
                if (File.Exists(_logPath))
                {
                    ProcessStartInfo start = new ProcessStartInfo();
                    start.FileName = "explorer.exe";
                    start.Arguments = "/select,\"" + _logPath + "\"";
                    start.UseShellExecute = true;
                    Process.Start(start);
                }
                else
                {
                    string folder = Path.GetDirectoryName(_logPath);
                    Directory.CreateDirectory(folder);
                    ProcessStartInfo start = new ProcessStartInfo();
                    start.FileName = "explorer.exe";
                    start.Arguments = "\"" + folder + "\"";
                    start.UseShellExecute = true;
                    Process.Start(start);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Не удалось открыть папку с журналом:\r\n" + ex.Message,
                    "Журнал", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Escape)
            {
                Close();
                e.Handled = true;
                return;
            }
            base.OnKeyDown(e);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _timer.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
