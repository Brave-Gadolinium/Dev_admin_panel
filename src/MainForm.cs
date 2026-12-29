using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Pult
{
    internal sealed class MainForm : Form, IMessageFilter
    {
        private const int Pad = 32;
        private const int SummaryY = 108;
        private const int HostY = 157;
        private const int Gap = 18;

        private readonly string _dataDir;
        private readonly ConfigStore _configStore;
        private readonly ProcessManager _manager;
        private readonly PanelConfig _config;
        private readonly string _startupWarning;
        private readonly ToolTip _tips;
        private readonly HeaderBar _header;
        private readonly Panel _content;
        private readonly Panel _viewport;
        private readonly Panel _canvas;
        private readonly VScrollBar _vScroll;
        private readonly Label _title;
        private readonly Label _subtitle;
        private readonly SummaryBar _summary;
        private readonly Panel _cardsHost;
        private readonly EmptyStatePanel _emptyState;
        private readonly Timer _timer;
        private readonly List<ProgramCard> _cards = new List<ProgramCard>();
        private readonly Dictionary<string, RuntimeInfo> _runtimeInfos = new Dictionary<string, RuntimeInfo>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, ProgramNetworkInfo> _networkInfos = new Dictionary<string, ProgramNetworkInfo>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, GitInfo> _gitInfos = new Dictionary<string, GitInfo>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, int> _gitVersions = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        private bool _shownOnce;
        private bool _syncingScroll;
        private int _scrollOffset;
        private int _maxOffset;
        private const int WmMouseWheel = 0x020A;

        public MainForm(string dataDir)
        {
            _dataDir = Path.GetFullPath(dataDir);
            _configStore = new ConfigStore(_dataDir);
            _config = _configStore.Load();
            _startupWarning = _configStore.LastWarning;
            _manager = new ProcessManager(_dataDir);
            _tips = new ToolTip();
            _tips.AutoPopDelay = 12000;
            _tips.InitialDelay = 450;
            _tips.ReshowDelay = 150;
            _tips.ShowAlways = true;

            Text = "Пульт — панель управления программами";
            AutoScaleDimensions = new SizeF(96f, 96f);
            AutoScaleMode = AutoScaleMode.Dpi;
            BackColor = Theme.Canvas;
            ClientSize = new Size(1320, 860);
            MinimumSize = new Size(1100, 720);
            StartPosition = FormStartPosition.CenterScreen;
            Font = Theme.Regular(9.5f);
            DoubleBuffered = true;
            KeyPreview = true;
            try
            {
                Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            }
            catch
            {
            }

            _header = new HeaderBar(_tips);
            _header.AddClicked += delegate { AddProgram(); };
            _header.RefreshClicked += delegate { RefreshFromDisk(); };

            _content = new Panel();
            _content.Dock = DockStyle.Fill;
            _content.BackColor = Theme.Canvas;

            // Собственная вертикальная прокрутка вместо AutoScroll: AutoScroll в WinForms
            // при сужении окна оставляет горизонтальную полосу и обрезает правый столбец.
            _viewport = new Panel();
            _viewport.BackColor = Theme.Canvas;
            _viewport.Location = new Point(0, 0);
            _content.Controls.Add(_viewport);

            _canvas = new Panel();
            _canvas.BackColor = Theme.Canvas;
            _canvas.Location = new Point(0, 0);
            _viewport.Controls.Add(_canvas);

            _vScroll = new VScrollBar();
            _vScroll.Visible = false;
            _vScroll.Width = SystemInformation.VerticalScrollBarWidth;
            _vScroll.Minimum = 0;
            _vScroll.SmallChange = 40;
            _vScroll.TabStop = true;
            _vScroll.AccessibleName = "Прокрутка списка программ";
            _vScroll.ValueChanged += delegate
            {
                if (!_syncingScroll) SetScrollOffset(_vScroll.Value);
            };
            _content.Controls.Add(_vScroll);

            _title = UILabel.Make("Панель программ", Theme.Semi(23f), Theme.Ink);
            _title.Location = new Point(Pad, 22);
            _canvas.Controls.Add(_title);

            _subtitle = new Label();
            _subtitle.Text = "Запуск и остановка в один клик, проверка Git и быстрый переход в веб-интерфейс. Закрытие панели не останавливает программы.";
            _subtitle.Font = Theme.Regular(9.75f);
            _subtitle.ForeColor = Theme.Muted;
            _subtitle.BackColor = Color.Transparent;
            _subtitle.AutoSize = false;
            _subtitle.AutoEllipsis = true;
            _subtitle.UseMnemonic = false;
            _subtitle.Location = new Point(Pad + 2, 65);
            _canvas.Controls.Add(_subtitle);

            _summary = new SummaryBar();
            _summary.Location = new Point(Pad, SummaryY);
            _canvas.Controls.Add(_summary);

            _cardsHost = new Panel();
            _cardsHost.BackColor = Theme.Canvas;
            _cardsHost.Location = new Point(Pad, HostY);
            _canvas.Controls.Add(_cardsHost);

            _emptyState = new EmptyStatePanel();
            _emptyState.Visible = false;
            _emptyState.AddClicked += delegate { AddProgram(); };
            _cardsHost.Controls.Add(_emptyState);

            Controls.Add(_content);
            Controls.Add(_header);
            _content.Resize += delegate { LayoutContent(); };
            Shown += OnShownHandler;
            FormClosed += delegate { _timer.Stop(); };

            _timer = new Timer();
            _timer.Interval = 1000;
            _timer.Tick += delegate { RefreshStatuses(); };

            Application.AddMessageFilter(this);
            RefreshStatuses();
            RebuildCards();
        }

        private void OnShownHandler(object sender, EventArgs e)
        {
            if (_shownOnce)
            {
                return;
            }
            _shownOnce = true;
            CheckAllGit();
            RefreshStatuses();
            _timer.Start();
            if (!string.IsNullOrEmpty(_startupWarning))
            {
                BeginInvoke((MethodInvoker)delegate
                {
                    if (!IsDisposed)
                    {
                        MessageBox.Show(this, _startupWarning, "Настройки панели", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    }
                });
            }
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            // На ноутбуках с масштабом 125–150 % окно в логических пикселях может
            // оказаться больше рабочего стола. Уменьшаем его до видимой области,
            // сохраняя минимально допустимый размер в пределах экрана.
            Rectangle area = Screen.FromControl(this).WorkingArea;
            int maxWidth = Math.Max(640, area.Width - 24);
            int maxHeight = Math.Max(480, area.Height - 24);
            if (Width > maxWidth || Height > maxHeight || MinimumSize.Width > maxWidth || MinimumSize.Height > maxHeight)
            {
                MinimumSize = new Size(Math.Min(MinimumSize.Width, maxWidth), Math.Min(MinimumSize.Height, maxHeight));
                int width = Math.Min(Width, maxWidth);
                int height = Math.Min(Height, maxHeight);
                Size = new Size(width, height);
                Location = new Point(area.Left + (area.Width - width) / 2, area.Top + (area.Height - height) / 2);
            }
        }

        private void LayoutContent()
        {
            int bodyWidth = _content.ClientSize.Width;
            int bodyHeight = _content.ClientSize.Height;
            if (bodyWidth <= 0 || bodyHeight <= 0)
            {
                return;
            }
            int scrollbarWidth = SystemInformation.VerticalScrollBarWidth;
            int count = _cards.Count;
            bool needScroll = false;
            int viewWidth = bodyWidth;
            int innerWidth = 0;
            int columns = 1;
            int cardWidth = 0;
            int hostHeight = 0;
            for (int pass = 0; pass < 4; pass++)
            {
                int candidateWidth = needScroll ? bodyWidth - scrollbarWidth : bodyWidth;
                int candidateInner = Math.Max(240, candidateWidth - Pad * 2);
                int candidateColumns = candidateInner >= 1100 ? 2 : 1;
                int candidateCardWidth = candidateColumns == 2 ? (candidateInner - Gap) / 2 : candidateInner;
                int candidateHostHeight;
                if (count == 0)
                {
                    candidateHostHeight = 326;
                }
                else
                {
                    int rows = (count + candidateColumns - 1) / candidateColumns;
                    candidateHostHeight = rows * ProgramCard.CardHeight + (rows - 1) * Gap;
                }
                bool required = HostY + candidateHostHeight + 28 > bodyHeight;
                viewWidth = candidateWidth;
                innerWidth = candidateInner;
                columns = candidateColumns;
                cardWidth = candidateCardWidth;
                hostHeight = candidateHostHeight;
                if (required == needScroll)
                {
                    break;
                }
                needScroll = required;
            }
            int contentHeight = HostY + hostHeight + 28;
            int maxOffset = Math.Max(0, contentHeight - bodyHeight);
            _maxOffset = maxOffset;
            _scrollOffset = Math.Max(0, Math.Min(_scrollOffset, maxOffset));

            _viewport.SetBounds(0, 0, viewWidth, bodyHeight);
            _vScroll.SetBounds(bodyWidth - scrollbarWidth, 0, scrollbarWidth, bodyHeight);
            _syncingScroll = true;
            _vScroll.Visible = needScroll;
            if (needScroll)
            {
                _vScroll.Maximum = Math.Max(1, contentHeight - 1);
                _vScroll.LargeChange = Math.Max(1, Math.Min(bodyHeight, _vScroll.Maximum));
            }
            else
            {
                _vScroll.Maximum = 1;
                _vScroll.LargeChange = 1;
            }

            _title.Location = new Point(Pad, 22);
            _subtitle.SetBounds(Pad + 2, 65, Math.Max(100, innerWidth - 2), 24);
            _summary.SetBounds(Pad, SummaryY, innerWidth, 36);
            if (count == 0)
            {
                _emptyState.SetBounds(0, 0, innerWidth, 326);
            }
            _cardsHost.SetBounds(Pad, HostY, innerWidth, hostHeight);
            for (int i = 0; i < count; i++)
            {
                int col = i % columns;
                int row = i / columns;
                _cards[i].SetBounds(col * (cardWidth + Gap), row * (ProgramCard.CardHeight + Gap), cardWidth, ProgramCard.CardHeight);
            }
            _canvas.SetBounds(0, -_scrollOffset, viewWidth, contentHeight);
            _vScroll.Value = Math.Min(_vScroll.Maximum, Math.Max(_vScroll.Minimum, _scrollOffset));
            _syncingScroll = false;
        }

        private void SetScrollOffset(int value)
        {
            if (value < 0) value = 0;
            if (value > _maxOffset) value = _maxOffset;
            if (value == _scrollOffset)
            {
                return;
            }
            _scrollOffset = value;
            _canvas.Top = -_scrollOffset;
            _syncingScroll = true;
            _vScroll.Value = Math.Min(_vScroll.Maximum, Math.Max(_vScroll.Minimum, _scrollOffset));
            _syncingScroll = false;
        }

        private void EnsureProgramVisible(ProgramCard card)
        {
            if (card == null) return;
            int top = _cardsHost.Top + card.Top;
            int bottom = _cardsHost.Top + card.Bottom;
            int desired = _scrollOffset;
            if (bottom + 24 > _scrollOffset + _viewport.Height)
            {
                desired = bottom + 24 - _viewport.Height;
            }
            if (top - 12 < desired)
            {
                desired = top - 12;
            }
            SetScrollOffset(desired);
        }

        public bool PreFilterMessage(ref Message m)
        {
            if (m.Msg != WmMouseWheel || Form.ActiveForm != this || !_viewport.IsHandleCreated)
            {
                return false;
            }
            Point point = Cursor.Position;
            if (!_viewport.RectangleToScreen(_viewport.ClientRectangle).Contains(point))
            {
                return false;
            }
            int delta = (short)((long)m.WParam.ToInt64() >> 16);
            if (delta == 0)
            {
                return false;
            }
            int notches = Math.Max(1, Math.Abs(delta) / 120);
            int lines = SystemInformation.MouseWheelScrollLines;
            if (lines <= 0) lines = 3;
            if (lines > 12) lines = 12;
            SetScrollOffset(_scrollOffset - Math.Sign(delta) * notches * lines * 36);
            return true;
        }

        private void RebuildCards()
        {
            _cardsHost.SuspendLayout();
            foreach (ProgramCard old in _cards)
            {
                _cardsHost.Controls.Remove(old);
                old.Dispose();
            }
            _cards.Clear();
            foreach (ProgramProfile profile in _config.Programs)
            {
                ProgramCard card = new ProgramCard(profile.Clone(), _tips);
                string profileId = profile.Id;
                card.StartClicked += delegate { StartProgram(profileId); };
                card.StopClicked += delegate { StopProgram(profileId); };
                card.WebClicked += delegate { OpenWeb(profileId); };
                card.EditClicked += delegate { EditProgram(profileId); };
                card.LogClicked += delegate { ShowLog(profileId); };
                card.OpenFolderClicked += delegate { ShowInFolder(profileId); };
                card.DeleteClicked += delegate { DeleteProgram(profileId); };
                card.GitCheckClicked += delegate { CheckGit(profileId); };
                card.NetworkClicked += delegate { ShowNetwork(profileId); };
                RuntimeInfo runtime;
                if (_runtimeInfos.TryGetValue(profileId, out runtime))
                {
                    card.SetRuntime(runtime);
                }
                GitInfo git;
                if (_gitInfos.TryGetValue(profileId, out git))
                {
                    card.SetGit(git);
                }
                ProgramNetworkInfo network;
                if (_networkInfos.TryGetValue(profileId, out network))
                {
                    card.SetNetwork(network);
                }
                _cards.Add(card);
                _cardsHost.Controls.Add(card);
                card.BringToFront();
            }
            _emptyState.Visible = _cards.Count == 0;
            if (_cards.Count == 0)
            {
                _emptyState.BringToFront();
            }
            _cardsHost.ResumeLayout(false);
            LayoutContent();
            UpdateSummary();
        }

        private ProgramProfile FindProfile(string id)
        {
            foreach (ProgramProfile profile in _config.Programs)
            {
                if (string.Equals(profile.Id, id, StringComparison.OrdinalIgnoreCase))
                {
                    return profile;
                }
            }
            return null;
        }

        private int IndexOfProfile(string id)
        {
            for (int i = 0; i < _config.Programs.Count; i++)
            {
                if (string.Equals(_config.Programs[i].Id, id, StringComparison.OrdinalIgnoreCase))
                {
                    return i;
                }
            }
            return -1;
        }

        private ProgramCard FindCard(string id)
        {
            foreach (ProgramCard card in _cards)
            {
                if (string.Equals(card.Profile.Id, id, StringComparison.OrdinalIgnoreCase))
                {
                    return card;
                }
            }
            return null;
        }

        private void UpdateSummary()
        {
            int total = _config.Programs.Count;
            int running = 0;
            int gitFound = 0;
            foreach (ProgramProfile profile in _config.Programs)
            {
                RuntimeInfo runtime;
                if (_runtimeInfos.TryGetValue(profile.Id, out runtime) && runtime.State == RunState.Running)
                {
                    running++;
                }
                GitInfo git;
                if (_gitInfos.TryGetValue(profile.Id, out git) && git.Presence == GitPresence.Repository)
                {
                    gitFound++;
                }
            }
            _summary.SetData(total, running, gitFound);
        }

        private void RefreshStatuses()
        {
            foreach (ProgramProfile profile in _config.Programs)
            {
                RuntimeInfo info;
                try
                {
                    info = _manager.GetStatus(profile.Id);
                }
                catch (Exception ex)
                {
                    info = RuntimeInfo.FromError("Ошибка проверки состояния: " + ex.Message);
                }
                RuntimeInfo old;
                bool same = _runtimeInfos.TryGetValue(profile.Id, out old) &&
                    old.State == info.State && old.Error == info.Error && old.Pid == info.Pid;
                _runtimeInfos[profile.Id] = info;
                ProgramCard card = FindCard(profile.Id);
                if (card != null && !card.IsBusy && !same)
                {
                    card.SetRuntime(info);
                }
            }
            UpdateSummary();
            RefreshNetworks();
        }

        private void RefreshNetworks()
        {
            try
            {
                Dictionary<string, ProgramNetworkInfo> fresh = _manager.InspectNetworks(_config.Programs);
                foreach (ProgramProfile profile in _config.Programs)
                {
                    ProgramNetworkInfo info;
                    if (!fresh.TryGetValue(profile.Id, out info) || info == null)
                    {
                        info = new ProgramNetworkInfo();
                        info.ProgramId = profile.Id;
                    }
                    _networkInfos[profile.Id] = info;
                    ProgramCard card = FindCard(profile.Id);
                    if (card != null)
                    {
                        card.SetNetwork(info);
                    }
                }
            }
            catch
            {
                // Сетевой обзор не должен мешать управлению процессами; повторим на следующем тике.
            }
        }

        private void AddProgram()
        {
            using (EditProgramDialog dialog = new EditProgramDialog(null))
            {
                if (dialog.ShowDialog(this) != DialogResult.OK || dialog.ResultProfile == null)
                {
                    return;
                }
                ProgramProfile profile = dialog.ResultProfile;
                _config.Programs.Add(profile);
                if (!TrySaveConfig("Не удалось добавить программу"))
                {
                    _config.Programs.Remove(profile);
                    return;
                }
                _runtimeInfos[profile.Id] = RuntimeInfo.Stopped();
                _networkInfos.Remove(profile.Id);
                _gitInfos.Remove(profile.Id);
                _gitVersions.Remove(profile.Id);
                RebuildCards();
                CheckGit(profile.Id);
                ProgramCard card = FindCard(profile.Id);
                if (card != null)
                {
                    EnsureProgramVisible(card);
                }
            }
        }

        private void EditProgram(string id)
        {
            int index = IndexOfProfile(id);
            if (index < 0)
            {
                return;
            }
            ProgramProfile old = _config.Programs[index].Clone();
            using (EditProgramDialog dialog = new EditProgramDialog(old))
            {
                if (dialog.ShowDialog(this) != DialogResult.OK || dialog.ResultProfile == null)
                {
                    return;
                }
                _config.Programs[index] = dialog.ResultProfile;
                if (!TrySaveConfig("Не удалось сохранить настройки программы"))
                {
                    _config.Programs[index] = old;
                    return;
                }
                _gitInfos.Remove(id);
                _networkInfos.Remove(id);
                int version;
                _gitVersions.TryGetValue(id, out version);
                _gitVersions[id] = version + 1;
                RebuildCards();
                CheckGit(id);
            }
        }

        private async void DeleteProgram(string id)
        {
            int index = IndexOfProfile(id);
            if (index < 0)
            {
                return;
            }
            ProgramProfile profile = _config.Programs[index];
            ProgramCard card = FindCard(id);
            if (card != null && card.IsBusy)
            {
                return;
            }
            RuntimeInfo runtime;
            try
            {
                runtime = _manager.GetStatus(id);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Не удалось проверить состояние программы:\r\n" + ex.Message,
                    "Удаление программы", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            bool wasRunning = runtime.State == RunState.Running;
            string question;
            if (wasRunning)
            {
                question = "Остановить программу «" + profile.Name + "» и удалить её карточку?\r\n\r\n" +
                    "Процесс будет завершён. Файлы проекта и журнал останутся на месте.";
            }
            else
            {
                question = "Удалить карточку программы «" + profile.Name + "»?\r\n\r\n" +
                    "Файлы проекта и журнал останутся на месте.";
            }
            DialogResult answer = MessageBox.Show(this, question, "Удаление программы", MessageBoxButtons.YesNo,
                wasRunning ? MessageBoxIcon.Warning : MessageBoxIcon.Question, MessageBoxDefaultButton.Button2);
            if (answer != DialogResult.Yes)
            {
                return;
            }
            if (wasRunning)
            {
                if (card != null) card.SetBusy(true, "Остановка…");
                OperationResult stopResult;
                try
                {
                    stopResult = await Task.Run(delegate { return _manager.Stop(id); });
                }
                catch (Exception ex)
                {
                    stopResult = new OperationResult(false, "Ошибка остановки: " + ex.Message, RuntimeInfo.FromError("Ошибка остановки: " + ex.Message));
                }
                if (IsDisposed)
                {
                    return;
                }
                if (!stopResult.Success)
                {
                    ProgramCard currentCard = FindCard(id);
                    if (currentCard != null) currentCard.SetBusy(false, "");
                    RefreshStatuses();
                    MessageBox.Show(this, stopResult.Message + "\r\n\r\nКарточка не удалена.", "Не удалось остановить программу",
                        MessageBoxButtons.OK, MessageBoxIcon.Error);
                    return;
                }
            }
            else
            {
                try { _manager.Stop(id); } catch { }
            }

            int freshIndex = IndexOfProfile(id);
            if (freshIndex < 0)
            {
                return;
            }
            ProgramProfile removed = _config.Programs[freshIndex];
            _config.Programs.RemoveAt(freshIndex);
            if (!TrySaveConfig("Не удалось удалить программу"))
            {
                _config.Programs.Insert(freshIndex, removed);
                RefreshStatuses();
                return;
            }
            _runtimeInfos.Remove(id);
            _gitInfos.Remove(id);
            int version;
            _gitVersions.TryGetValue(id, out version);
            _gitVersions[id] = version + 1;
            RebuildCards();
        }

        private async void StartProgram(string id)
        {
            ProgramProfile profile = FindProfile(id);
            ProgramCard card = FindCard(id);
            if (profile == null || card == null || card.IsBusy)
            {
                return;
            }
            RuntimeInfo current;
            try
            {
                current = _manager.GetStatus(id);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Не удалось проверить состояние программы:\r\n" + ex.Message,
                    "Запуск программы", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            if (current.State == RunState.Running)
            {
                card.SetRuntime(current);
                _runtimeInfos[id] = current;
                UpdateSummary();
                return;
            }
            card.SetBusy(true, "Запуск…");
            ProgramProfile snapshot = profile.Clone();
            OperationResult result;
            try
            {
                result = await Task.Run(delegate { return _manager.Start(snapshot); });
            }
            catch (Exception ex)
            {
                string message = "Внутренняя ошибка запуска: " + ex.Message;
                result = new OperationResult(false, message, RuntimeInfo.FromError(message));
            }
            if (IsDisposed || !IsHandleCreated)
            {
                return;
            }
            _runtimeInfos[id] = result.Info;
            ProgramCard currentCard = FindCard(id);
            if (currentCard != null)
            {
                currentCard.SetBusy(false, "");
                currentCard.SetRuntime(result.Info);
            }
            UpdateSummary();
            if (!result.Success)
            {
                MessageBox.Show(this, result.Message + "\r\n\r\nПоследние строки журнала: меню «⋯» → «Журнал программы».",
                    "Не удалось запустить программу", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private async void StopProgram(string id)
        {
            ProgramCard card = FindCard(id);
            if (card == null || card.IsBusy)
            {
                return;
            }
            RuntimeInfo current;
            try
            {
                current = _manager.GetStatus(id);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Не удалось проверить состояние программы:\r\n" + ex.Message,
                    "Остановка программы", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            if (current.State != RunState.Running)
            {
                _runtimeInfos[id] = current;
                card.SetRuntime(current);
                UpdateSummary();
                return;
            }
            card.SetBusy(true, "Остановка…");
            OperationResult result;
            try
            {
                result = await Task.Run(delegate { return _manager.Stop(id); });
            }
            catch (Exception ex)
            {
                string message = "Ошибка остановки: " + ex.Message;
                result = new OperationResult(false, message, RuntimeInfo.FromError(message));
            }
            if (IsDisposed || !IsHandleCreated)
            {
                return;
            }
            ProgramCard currentCard = FindCard(id);
            if (currentCard != null)
            {
                currentCard.SetBusy(false, "");
                currentCard.SetRuntime(result.Info);
            }
            if (result.Success)
            {
                _runtimeInfos[id] = RuntimeInfo.Stopped();
            }
            else
            {
                _runtimeInfos[id] = result.Info;
            }
            UpdateSummary();
            if (!result.Success)
            {
                MessageBox.Show(this, result.Message, "Не удалось остановить программу", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        /// <summary>
        /// Локальный порт может быть занят чужой программой: например, ручным
        /// запуском другого сервера или соседней карточкой. В этом случае не
        /// открываем адрес молча, а показываем владельца и спрашиваем подтверждение.
        /// </summary>
        private bool ConfirmOpenWebUrl(string id, string url)
        {
            Uri uri;
            if (!Uri.TryCreate(url, UriKind.Absolute, out uri) || !uri.IsLoopback || uri.Port <= 0)
            {
                return true;
            }
            WebEndpointInfo endpoint = _manager.InspectWebEndpoint(id, uri.Port);
            if (endpoint.State != WebEndpointState.Foreign)
            {
                return true;
            }
            string owners = endpoint.OwnerNames.Count > 0
                ? string.Join(", ", endpoint.OwnerNames.ToArray())
                : ("PID " + string.Join(", ", endpoint.OwnerPids.ToArray()));
            StringBuilder message = new StringBuilder();
            message.Append("Адрес ").Append(url).Append(" сейчас обслуживает чужая программа: ").Append(owners).Append(".");
            ProgramProfile other = endpoint.OtherProgramId.Length > 0 ? FindProfile(endpoint.OtherProgramId) : null;
            if (other != null)
            {
                message.Append("\r\nЭто веб-интерфейс карточки «").Append(other.Name).Append("».");
            }
            else
            {
                message.Append("\r\nЭтот процесс не запущен данной карточкой из «Пульта»: возможно, его запустили вручную или из другого приложения.");
            }
            message.Append("\r\n\r\nВсё равно открыть этот адрес?");
            DialogResult answer = MessageBox.Show(this, message.ToString(),
                "Веб-интерфейс: порт занят другой программой", MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
            return answer == DialogResult.Yes;
        }

        private void OpenWeb(string id)
        {
            ProgramProfile profile = FindProfile(id);
            if (profile == null)
            {
                return;
            }
            string url = UrlHelper.NormalizeWebUrl(profile.WebUrl);
            if (string.IsNullOrEmpty(url))
            {
                return;
            }
            if (!ConfirmOpenWebUrl(id, url))
            {
                return;
            }
            try
            {
                string browser = (Environment.GetEnvironmentVariable("PULT_BROWSER") ?? "").Trim().Trim('"');
                ProcessStartInfo start = new ProcessStartInfo();
                start.UseShellExecute = true;
                if (browser.Length > 0)
                {
                    // Необязательный выбор браузера: PULT_BROWSER=C:\Path\browser.exe
                    start.FileName = browser;
                    start.Arguments = "\"" + url + "\"";
                }
                else
                {
                    start.FileName = url;
                }
                Process.Start(start);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Не удалось открыть веб-интерфейс:\r\n" + url + "\r\n\r\n" + ex.Message,
                    "Веб-интерфейс", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void ShowLog(string id)
        {
            ProgramProfile profile = FindProfile(id);
            if (profile == null)
            {
                return;
            }
            using (LogForm form = new LogForm(profile.Clone(), _manager.GetLogPath(id)))
            {
                form.ShowDialog(this);
            }
            RefreshStatuses();
        }

        private void ShowNetwork(string id)
        {
            ProgramProfile profile = FindProfile(id);
            if (profile == null)
            {
                return;
            }
            ProgramNetworkInfo info;
            if (!_networkInfos.TryGetValue(id, out info) || info == null)
            {
                try
                {
                    List<ProgramProfile> one = new List<ProgramProfile>();
                    one.Add(profile);
                    Dictionary<string, ProgramNetworkInfo> map = _manager.InspectNetworks(one);
                    if (!map.TryGetValue(id, out info) || info == null) info = new ProgramNetworkInfo();
                }
                catch (Exception ex)
                {
                    info = new ProgramNetworkInfo();
                    info.Error = "Не удалось получить сетевые данные: " + ex.Message;
                }
            }
            RuntimeInfo runtime;
            try
            {
                runtime = _manager.GetStatus(id);
            }
            catch (Exception ex)
            {
                runtime = RuntimeInfo.FromError("Ошибка проверки состояния: " + ex.Message);
            }
            using (NetworkDetailsForm form = new NetworkDetailsForm(_manager, profile.Clone(), info, runtime))
            {
                form.ShowDialog(this);
            }
            RefreshStatuses();
        }

        private void ShowInFolder(string id)
        {
            ProgramProfile profile = FindProfile(id);
            if (profile == null)
            {
                return;
            }
            string folder = (profile.Folder ?? "").Trim();
            if (folder.Length == 0)
            {
                MessageBox.Show(this, "Для этой программы не указана папка проекта.",
                    "Показать в папке", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            try
            {
                folder = Path.GetFullPath(Environment.ExpandEnvironmentVariables(folder));
                if (!Directory.Exists(folder))
                {
                    MessageBox.Show(this, "Папка проекта не найдена:\r\n\r\n" + folder,
                        "Показать в папке", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                ProcessStartInfo start = new ProcessStartInfo();
                start.FileName = folder;
                start.UseShellExecute = true;
                Process.Start(start);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Не удалось открыть папку проекта:\r\n\r\n" + folder + "\r\n\r\n" + ex.Message,
                    "Показать в папке", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void CheckAllGit()
        {
            foreach (ProgramProfile profile in _config.Programs)
            {
                CheckGit(profile.Id);
            }
        }

        private async void CheckGit(string id)
        {
            ProgramProfile profile = FindProfile(id);
            if (profile == null)
            {
                return;
            }
            int version;
            _gitVersions.TryGetValue(id, out version);
            version++;
            _gitVersions[id] = version;
            GitInfo checking = GitInfo.Checking();
            _gitInfos[id] = checking;
            ProgramCard card = FindCard(id);
            if (card != null && !card.IsBusy)
            {
                card.SetGit(checking);
            }
            string folder = profile.Folder;
            GitInfo result;
            try
            {
                result = await Task.Run(delegate { return GitChecker.Check(folder); });
            }
            catch (Exception ex)
            {
                result = new GitInfo();
                result.Presence = GitPresence.CheckFailed;
                result.Detail = "Не удалось проверить Git: " + ex.Message;
            }
            if (IsDisposed || !IsHandleCreated)
            {
                return;
            }
            int currentVersion;
            if (!_gitVersions.TryGetValue(id, out currentVersion) || currentVersion != version)
            {
                return;
            }
            ProgramProfile currentProfile = FindProfile(id);
            if (currentProfile == null || !string.Equals(currentProfile.Folder, folder, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }
            _gitInfos[id] = result;
            card = FindCard(id);
            if (card != null)
            {
                card.SetGit(result);
            }
            UpdateSummary();
        }

        private void RefreshFromDisk()
        {
            foreach (ProgramCard card in _cards)
            {
                if (card.IsBusy)
                {
                    return;
                }
            }
            PanelConfig fresh = _configStore.Load();
            if (!string.IsNullOrEmpty(_configStore.LastWarning))
            {
                MessageBox.Show(this, _configStore.LastWarning, "Настройки панели", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            _config.SchemaVersion = fresh.SchemaVersion;
            _config.Programs.Clear();
            _config.Programs.AddRange(fresh.Programs);
            _gitInfos.Clear();
            _gitVersions.Clear();
            _networkInfos.Clear();
            RebuildCards();
            RefreshStatuses();
            CheckAllGit();
        }

        private bool TrySaveConfig(string errorTitle)
        {
            try
            {
                _configStore.Save(_config);
                return true;
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Не удалось сохранить настройки:\r\n" + ex.Message + "\r\n\r\n" +
                    "Файл настроек: " + _configStore.ConfigPath, errorTitle, MessageBoxButtons.OK, MessageBoxIcon.Error);
                return false;
            }
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.Control && e.KeyCode == Keys.N)
            {
                AddProgram();
                e.Handled = true;
                e.SuppressKeyPress = true;
                return;
            }
            if (e.KeyCode == Keys.F5)
            {
                RefreshFromDisk();
                e.Handled = true;
                e.SuppressKeyPress = true;
                return;
            }
            if (e.KeyCode == Keys.PageDown && _maxOffset > 0)
            {
                SetScrollOffset(_scrollOffset + Math.Max(120, _viewport.Height - 90));
                e.Handled = true;
                e.SuppressKeyPress = true;
                return;
            }
            if (e.KeyCode == Keys.PageUp && _maxOffset > 0)
            {
                SetScrollOffset(_scrollOffset - Math.Max(120, _viewport.Height - 90));
                e.Handled = true;
                e.SuppressKeyPress = true;
                return;
            }
            base.OnKeyDown(e);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (_timer != null) _timer.Dispose();
                if (_manager != null) _manager.Dispose();
                if (_tips != null) _tips.Dispose();
                Application.RemoveMessageFilter(this);
            }
            base.Dispose(disposing);
        }
    }
}
