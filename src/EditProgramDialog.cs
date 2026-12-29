using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace Pult
{
    internal sealed class EditProgramDialog : Form
    {
        private const int ContentWidth = 612;
        private const int LeftPad = 28;

        private readonly ProgramProfile _original;
        private readonly bool _editing;
        private readonly RoundedTextBox _nameInput;
        private readonly RoundedTextBox _folderInput;
        private readonly RoundedTextBox _commandInput;
        private readonly RoundedTextBox _urlInput;
        private readonly RoundedTextBox _portsInput;
        private readonly RoundedButton _browseFolderButton;
        private readonly RoundedButton _browseFileButton;
        private readonly RoundedButton _saveButton;
        private readonly RoundedButton _cancelButton;
        private readonly ColorDotButton[] _swatches;
        private readonly ToolTip _tips;
        private int _accentIndex;

        public ProgramProfile ResultProfile { get; private set; }

        public EditProgramDialog(ProgramProfile existing)
        {
            _original = existing;
            _editing = existing != null;
            SuspendLayout();
            AutoScaleDimensions = new SizeF(96f, 96f);
            AutoScaleMode = AutoScaleMode.Dpi;
            BackColor = Color.White;
            ClientSize = new Size(668, 632);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            ShowIcon = false;
            StartPosition = FormStartPosition.CenterParent;
            Text = _editing ? "Настройки программы" : "Новая программа";
            KeyPreview = true;
            _tips = new ToolTip();

            Label title = UILabel.Make(_editing ? "Настройки программы" : "Новая программа", Theme.Semi(17f), Theme.Ink);
            title.Location = new Point(LeftPad, 20);
            Controls.Add(title);

            Label subtitle = UILabel.Make(
                _editing ? "Изменения применятся к следующему запуску программы." : "Панель не меняет код программы — она только запускает её и открывает веб-интерфейс.",
                Theme.Regular(9f), Theme.Muted);
            subtitle.Location = new Point(LeftPad + 1, 56);
            Controls.Add(subtitle);

            AddLabel("Название программы", 98);
            _nameInput = MakeInput(LeftPad, 120, ContentWidth, "Например: Печать «Честный ЗНАК»");
            _nameInput.Inner.AccessibleName = "Название программы";
            Controls.Add(_nameInput);

            AddLabel("Папка проекта", 176);
            _folderInput = MakeInput(LeftPad, 198, 488, @"Например: D:\Мои проекты\Печать");
            _folderInput.Inner.AccessibleName = "Папка проекта";
            Controls.Add(_folderInput);
            _browseFolderButton = MakeBrowseButton("Обзор…", IconKind.Folder);
            _browseFolderButton.SetBounds(524, 198, 116, 40);
            _browseFolderButton.Click += delegate { BrowseFolder(); };
            _tips.SetToolTip(_browseFolderButton, "Выбрать папку проекта");
            Controls.Add(_browseFolderButton);

            AddLabel("Команда запуска", 254);
            _commandInput = MakeInput(LeftPad, 276, 488, @"Например: python app.py или npm run dev");
            _commandInput.Inner.AccessibleName = "Команда запуска";
            Controls.Add(_commandInput);
            _browseFileButton = MakeBrowseButton("Файл…", IconKind.Folder);
            _browseFileButton.SetBounds(524, 276, 116, 40);
            _browseFileButton.Click += delegate { BrowseFile(); };
            _tips.SetToolTip(_browseFileButton, "Выбрать исполняемый файл или сценарий");
            Controls.Add(_browseFileButton);

            Label commandHelp = UILabel.Make(
                "Одна строка. Запускается из папки проекта. Например: python app.py, npm run dev, app.exe --flag.",
                Theme.Regular(8.5f), Theme.Muted);
            commandHelp.Location = new Point(LeftPad + 2, 321);
            Controls.Add(commandHelp);

            AddLabel("Адрес веб-интерфейса (необязательно)", 360);
            _urlInput = MakeInput(LeftPad, 382, 370, "Например: http://localhost:5000");
            _urlInput.Inner.AccessibleName = "Адрес веб-интерфейса";
            Controls.Add(_urlInput);

            Label portsLabel = UILabel.Make("Порты (необязательно)", Theme.Semi(9f), Theme.Text);
            portsLabel.Location = new Point(414, 360);
            Controls.Add(portsLabel);
            _portsInput = MakeInput(414, 382, 226, "8765, 8766");
            _portsInput.Inner.AccessibleName = "Порты программы";
            _portsInput.TabIndex = 6;
            _tips.SetToolTip(_portsInput, "Порты через запятую или пробел. Панель покажет, кто их слушает и куда подключена программа.");
            Controls.Add(_portsInput);

            Label urlHelp = UILabel.Make(
                "Без адреса кнопка «Веб-интерфейс» неактивна. Порты — через запятую; это подсказка для карточки и проверки конфликтов.",
                Theme.Regular(8.5f), Theme.Muted);
            urlHelp.Location = new Point(LeftPad + 2, 427);
            Controls.Add(urlHelp);

            AddLabel("Цвет карточки", 460);
            _swatches = new ColorDotButton[UrlHelper.DefaultAccents.Length];
            string[] colorNames = new string[] { "Индиго", "Бирюзовый", "Янтарный", "Розовый", "Синий", "Фиолетовый" };
            for (int i = 0; i < _swatches.Length; i++)
            {
                ColorDotButton swatch = new ColorDotButton();
                swatch.Accent = Theme.Hex(UrlHelper.DefaultAccents[i]);
                swatch.SetBounds(LeftPad + i * 42, 482, 34, 34);
                swatch.AccessibleName = "Цвет карточки: " + colorNames[i];
                swatch.TabIndex = 7 + i;
                int selected = i;
                swatch.Click += delegate { SelectAccent(selected); };
                _tips.SetToolTip(swatch, colorNames[i]);
                Controls.Add(swatch);
                _swatches[i] = swatch;
            }

            _cancelButton = new RoundedButton();
            _cancelButton.Text = "Отмена";
            _cancelButton.Font = Theme.Semi(9.5f);
            _cancelButton.FillColor = Color.White;
            _cancelButton.HoverColor = Color.FromArgb(245, 247, 251);
            _cancelButton.PressedColor = Color.FromArgb(235, 239, 246);
            _cancelButton.BorderColor = Theme.Border;
            _cancelButton.ForeColor = Theme.Text;
            _cancelButton.SetBounds(360, 558, 116, 42);
            _cancelButton.DialogResult = DialogResult.Cancel;
            _cancelButton.TabIndex = 13;
            Controls.Add(_cancelButton);

            _saveButton = new RoundedButton();
            _saveButton.Text = _editing ? "Сохранить" : "Добавить программу";
            _saveButton.Font = Theme.Semi(9.5f);
            _saveButton.FillColor = Theme.Accent;
            _saveButton.HoverColor = Theme.Darken(Theme.Accent, 0.09f);
            _saveButton.PressedColor = Theme.Darken(Theme.Accent, 0.17f);
            _saveButton.BorderColor = Color.Empty;
            _saveButton.ForeColor = Color.White;
            _saveButton.SetBounds(486, 558, 154, 42);
            _saveButton.TabIndex = 14;
            _saveButton.Click += delegate { TrySave(); };
            Controls.Add(_saveButton);

            _nameInput.TabIndex = 0;
            _folderInput.TabIndex = 1;
            _browseFolderButton.TabIndex = 2;
            _commandInput.TabIndex = 3;
            _browseFileButton.TabIndex = 4;
            _urlInput.TabIndex = 5;

            if (_editing)
            {
                _nameInput.Value = existing.Name;
                _folderInput.Value = existing.Folder;
                _commandInput.Value = existing.Command;
                _urlInput.Value = existing.WebUrl;
                _portsInput.Value = FormatPorts(existing.Ports);
                _accentIndex = Array.IndexOf(UrlHelper.DefaultAccents, existing.Accent);
                if (_accentIndex < 0)
                {
                    _accentIndex = 0;
                }
            }
            else
            {
                _accentIndex = 0;
            }
            SelectAccent(_accentIndex);
            ResumeLayout(false);
            Shown += delegate
            {
                BeginInvoke((MethodInvoker)delegate { _nameInput.FocusInput(); });
            };
        }

        private void AddLabel(string text, int y)
        {
            Label label = UILabel.Make(text, Theme.Semi(9f), Theme.Text);
            label.Location = new Point(LeftPad, y);
            Controls.Add(label);
        }

        private static RoundedTextBox MakeInput(int x, int y, int width, string cue)
        {
            RoundedTextBox input = new RoundedTextBox();
            input.SetBounds(x, y, width, 40);
            input.Cue = cue;
            return input;
        }

        private static RoundedButton MakeBrowseButton(string text, IconKind icon)
        {
            RoundedButton button = new RoundedButton();
            button.Text = text;
            button.Icon = icon;
            button.IconSize = 14f;
            button.IconGap = 6f;
            button.Font = Theme.Semi(9f);
            button.ForeColor = Theme.Text;
            button.FillColor = Color.FromArgb(244, 246, 250);
            button.HoverColor = Color.FromArgb(235, 239, 246);
            button.PressedColor = Color.FromArgb(226, 231, 241);
            button.BorderColor = Theme.Border;
            button.CornerRadius = 10;
            return button;
        }

        private void SelectAccent(int index)
        {
            if (index < 0 || index >= _swatches.Length)
            {
                index = 0;
            }
            _accentIndex = index;
            for (int i = 0; i < _swatches.Length; i++)
            {
                _swatches[i].Selected = i == index;
            }
        }

        private void BrowseFolder()
        {
            using (FolderBrowserDialog dialog = new FolderBrowserDialog())
            {
                dialog.Description = "Выберите папку проекта";
                dialog.ShowNewFolderButton = false;
                string current = SafeFolderPath();
                if (!string.IsNullOrEmpty(current) && Directory.Exists(current))
                {
                    dialog.SelectedPath = current;
                }
                if (dialog.ShowDialog(this) == DialogResult.OK)
                {
                    _folderInput.Value = dialog.SelectedPath;
                    if (_nameInput.Value.Trim().Length == 0)
                    {
                        try
                        {
                            string trimmed = dialog.SelectedPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                            string leaf = Path.GetFileName(trimmed);
                            if (!string.IsNullOrEmpty(leaf))
                            {
                                _nameInput.Value = leaf;
                            }
                        }
                        catch
                        {
                        }
                    }
                }
            }
        }

        private void BrowseFile()
        {
            using (OpenFileDialog dialog = new OpenFileDialog())
            {
                dialog.Title = "Выберите исполняемый файл или сценарий";
                dialog.Filter = "Программы и сценарии|*.exe;*.cmd;*.bat;*.ps1;*.py;*.js;*.jar|Все файлы|*.*";
                dialog.CheckFileExists = true;
                dialog.Multiselect = false;
                string folder = SafeFolderPath();
                if (!string.IsNullOrEmpty(folder) && Directory.Exists(folder))
                {
                    dialog.InitialDirectory = folder;
                }
                if (dialog.ShowDialog(this) == DialogResult.OK)
                {
                    string file = dialog.FileName;
                    string quoted = "\"" + file + "\"";
                    string ext = Path.GetExtension(file).ToLowerInvariant();
                    if (ext == ".py")
                    {
                        _commandInput.Value = "python " + quoted;
                    }
                    else if (ext == ".js")
                    {
                        _commandInput.Value = "node " + quoted;
                    }
                    else if (ext == ".jar")
                    {
                        _commandInput.Value = "java -jar " + quoted;
                    }
                    else if (ext == ".ps1")
                    {
                        _commandInput.Value = "powershell -NoProfile -ExecutionPolicy Bypass -File " + quoted;
                    }
                    else
                    {
                        _commandInput.Value = quoted;
                    }
                    _commandInput.FocusInput();
                    _commandInput.Inner.SelectionStart = _commandInput.Value.Length;
                }
            }
        }

        private string SafeFolderPath()
        {
            try
            {
                string raw = _folderInput.Value.Trim().Trim('"');
                if (raw.Length == 0) return "";
                return Path.GetFullPath(Environment.ExpandEnvironmentVariables(raw));
            }
            catch
            {
                return "";
            }
        }

        private void TrySave()
        {
            string name = _nameInput.Value.Trim();
            if (name.Length == 0)
            {
                ShowValidation("Укажите название программы.", _nameInput);
                return;
            }
            if (name.Length > 100)
            {
                ShowValidation("Название программы слишком длинное — сократите его до 100 символов.", _nameInput);
                return;
            }

            string folderRaw = _folderInput.Value.Trim().Trim('"').Trim();
            if (folderRaw.Length == 0)
            {
                ShowValidation("Укажите папку проекта.", _folderInput);
                return;
            }
            string folder;
            try
            {
                folder = Path.GetFullPath(Environment.ExpandEnvironmentVariables(folderRaw));
            }
            catch (Exception ex)
            {
                ShowValidation("Некорректный путь к папке проекта: " + ex.Message, _folderInput);
                return;
            }
            if (!Directory.Exists(folder))
            {
                ShowValidation("Папка проекта не найдена:\r\n" + folder, _folderInput);
                return;
            }

            string command = _commandInput.Value.Trim();
            if (command.Length == 0)
            {
                ShowValidation("Укажите команду запуска. Например: python app.py или путь к EXE-файлу.", _commandInput);
                return;
            }
            if (command.IndexOf('\r') >= 0 || command.IndexOf('\n') >= 0)
            {
                ShowValidation("Команда запуска должна быть записана одной строкой.", _commandInput);
                return;
            }

            string urlRaw = _urlInput.Value.Trim();
            string url = UrlHelper.NormalizeWebUrl(urlRaw);
            if (url == null)
            {
                ShowValidation("Адрес веб-интерфейса должен начинаться с http:// или https://.\r\nНапример: http://localhost:5000", _urlInput);
                return;
            }

            string portsRaw = _portsInput.Value.Trim();
            List<int> ports = new List<int>();
            if (portsRaw.Length > 0)
            {
                string[] tokens = portsRaw.Split(new char[] { ',', ';', ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                foreach (string token in tokens)
                {
                    int port;
                    if (!int.TryParse(token, System.Globalization.NumberStyles.None,
                        System.Globalization.CultureInfo.InvariantCulture, out port) || port < 1 || port > 65535)
                    {
                        ShowValidation("Порты указываются числами от 1 до 65535 через запятую или пробел.\r\nНапример: 8765, 8080", _portsInput);
                        return;
                    }
                    if (!ports.Contains(port)) ports.Add(port);
                }
                if (ports.Count > 16)
                {
                    ShowValidation("Для одной карточки достаточно не более 16 портов.", _portsInput);
                    return;
                }
            }

            ProgramProfile profile = _original != null ? _original.Clone() : new ProgramProfile();
            if (!_editing)
            {
                profile.Id = Guid.NewGuid().ToString("D");
                profile.WorkingDirectory = "";
            }
            profile.Name = name;
            profile.Folder = folder;
            profile.Command = command;
            profile.WebUrl = url;
            profile.Ports = ports;
            profile.Accent = UrlHelper.DefaultAccents[_accentIndex];
            ResultProfile = profile;
            DialogResult = DialogResult.OK;
            Close();
        }

        private void ShowValidation(string message, RoundedTextBox focus)
        {
            MessageBox.Show(this, message, "Проверьте данные", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            focus.FocusInput();
        }

        private static string FormatPorts(List<int> ports)
        {
            if (ports == null || ports.Count == 0) return "";
            string[] parts = new string[ports.Count];
            for (int i = 0; i < ports.Count; i++) parts[i] = ports[i].ToString();
            return string.Join(", ", parts);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Escape)
            {
                DialogResult = DialogResult.Cancel;
                Close();
                e.Handled = true;
                return;
            }
            base.OnKeyDown(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using (Pen pen = new Pen(Theme.BorderSoft, 1f))
            {
                e.Graphics.DrawLine(pen, LeftPad, 536, ClientSize.Width - LeftPad, 536);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _tips.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
