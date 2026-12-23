using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using LibreHardwareMonitor.Hardware;

namespace LocalFanControl
{
    public sealed class MainForm : Form
    {
        private static readonly Color BackgroundColor = Color.FromArgb(9, 14, 24);
        private static readonly Color CardColor = Color.FromArgb(17, 24, 39);
        private static readonly Color BorderColor = Color.FromArgb(39, 51, 72);
        private static readonly Color TextColor = Color.FromArgb(226, 232, 240);
        private static readonly Color MutedColor = Color.FromArgb(148, 163, 184);
        private static readonly Color AccentColor = Color.FromArgb(56, 189, 248);
        private static readonly Color GreenColor = Color.FromArgb(74, 222, 128);
        private static readonly Color OrangeColor = Color.FromArgb(251, 146, 60);
        private static readonly Color RedColor = Color.FromArgb(248, 113, 113);
        private static readonly Color PurpleColor = Color.FromArgb(192, 132, 252);
        private static readonly Color InputColor = Color.FromArgb(12, 18, 30);
        private static readonly string[] BalancedCurve = { "30:30", "45:40", "55:50", "65:70", "75:90", "85:100" };
        private const int ColEnabled = 0;
        private const int ColName = 1;
        private const int ColGroup = 2;
        private const int ColRpm = 3;
        private const int ColDuty = 4;
        private const int ColMode = 5;
        private const int ColState = 6;

        private sealed class ComboItem<T>
        {
            public string Text { get; private set; }
            public T Value { get; private set; }

            public ComboItem(string text, T value)
            {
                Text = text;
                Value = value;
            }

            public override string ToString()
            {
                return Text;
            }
        }

        private readonly bool _startHidden;
        private readonly string _configPath;
        private readonly string _logPath;
        private readonly object _logLock = new object();
        private readonly Timer _timer;
        private readonly Timer _testTimer;
        private readonly NotifyIcon _trayIcon;
        private readonly HistoryChart _historyChart;
        private readonly Dictionary<string, DataGridViewRow> _fanRows = new Dictionary<string, DataGridViewRow>();
        private readonly Dictionary<int, string> _channelNames = new Dictionary<int, string>
        {
            { 0, "Chassis Fan 1" },
            { 2, "Chassis Fan 2" },
            { 3, "Chassis Fan 3" }
        };

        private AppConfig _config;
        private FanHardware _hardware;
        private FanController _controller;
        private FanTestSession _testSession;
        private McpHttpServer _mcpServer;
        private HardwareSnapshot _lastSnapshot;
        private Label _temperatureValueLabel;
        private Label _temperatureSubtitleLabel;
        private Label _cpuValueLabel;
        private Label _memoryValueLabel;
        private Label _gpuMemoryValueLabel;
        private Label _targetValueLabel;
        private Label _modeValueLabel;
        private Label _statusLabel;
        private Label _hardwareLabel;
        private Label _fanCardSubtitleLabel;
        private Label _testStatusLabel;
        private Label _chartSubtitleLabel;
        private Label _mcpStatusLabel;
        private DataGridView _fanGrid;
        private TextBox _curveTextBox;
        private ComboBox _temperatureSourceCombo;
        private ComboBox _strategyCombo;
        private NumericUpDown _fixedDutyNumeric;
        private NumericUpDown _hysteresisNumeric;
        private NumericUpDown _intervalNumeric;
        private NumericUpDown _failsafeNumeric;
        private NumericUpDown _testDutyNumeric;
        private NumericUpDown _testDurationNumeric;
        private CheckBox _autoStartCheck;
        private CheckBox _autoControlCheck;
        private CheckBox _mcpCheck;
        private NumericUpDown _mcpPortNumeric;
        private Button _identifyButton;
        private Button _startButton;
        private Button _stopButton;
        private Button _restoreButton;
        private Button _testStartButton;
        private Button _testStopButton;
        private TextBox _logTextBox;
        private string _temperatureSourceSignature;
        private bool _temperatureFailureLogged;
        private bool _closingHandled;
        private bool _loadingUi;
        private bool _syncingGrid;
        private bool _syncingSourceCombo;

        public MainForm(bool startHidden)
        {
            _startHidden = startHidden;
            Text = "本机风扇控制  1.3.0";
            StartPosition = FormStartPosition.Manual;
            Location = new Point(40, 12);
            ClientSize = new Size(1320, 1128);
            MinimumSize = new Size(1180, 800);
            BackColor = BackgroundColor;
            ForeColor = TextColor;
            Font = new Font("Microsoft YaHei UI", 9);
            DoubleBuffered = true;
            AutoScaleMode = AutoScaleMode.Dpi;

            _configPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "config.xml");
            _logPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "logs", "fan_control.log");
            _timer = new Timer { Interval = 2000 };
            _timer.Tick += Timer_Tick;
            _testTimer = new Timer { Interval = 250 };
            _testTimer.Tick += TestTimer_Tick;
            _historyChart = new HistoryChart { Dock = DockStyle.Fill };
            _trayIcon = new NotifyIcon
            {
                Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath),
                Text = "本机风扇控制",
                Visible = true
            };

            BuildUi();
            BuildTrayMenu();
            LoadConfiguration();
            InitializeHardware();
            UpdateButtons();
            StartMcpServer();
            _timer.Start();
        }

        private void BuildUi()
        {
            Panel header = new Panel
            {
                Dock = DockStyle.Top,
                Height = 90,
                Padding = new Padding(20, 14, 20, 12),
                BackColor = CardColor
            };
            Label title = new Label
            {
                Text = "本机机箱风扇控制",
                Font = new Font("Microsoft YaHei UI", 20, FontStyle.Bold),
                ForeColor = TextColor,
                AutoSize = true,
                Location = new Point(20, 10)
            };
            _hardwareLabel = new Label
            {
                Text = "正在识别硬件…",
                ForeColor = MutedColor,
                AutoSize = false,
                AutoEllipsis = true,
                Width = 760,
                Height = 20,
                Location = new Point(22, 54),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
            };
            _statusLabel = new Label
            {
                Text = "初始化中",
                ForeColor = AccentColor,
                AutoSize = true,
                Location = new Point(880, 16)
            };
            _startButton = MakeButton("启动温控", AccentColor, 108);
            _startButton.Location = new Point(880, 44);
            _startButton.Click += StartButton_Click;
            _stopButton = MakeButton("停止并恢复", OrangeColor, 108);
            _stopButton.Location = new Point(996, 44);
            _stopButton.Click += StopButton_Click;
            _restoreButton = MakeButton("交还 BIOS", MutedColor, 108);
            _restoreButton.Location = new Point(1112, 44);
            _restoreButton.Click += RestoreButton_Click;
            header.Controls.Add(title);
            header.Controls.Add(_hardwareLabel);
            header.Controls.Add(_statusLabel);
            header.Controls.Add(_startButton);
            header.Controls.Add(_stopButton);
            header.Controls.Add(_restoreButton);
            header.Resize += (sender, args) =>
            {
                int right = header.ClientSize.Width - 20;
                _restoreButton.Left = Math.Max(500, right - _restoreButton.Width);
                _stopButton.Left = _restoreButton.Left - 10 - _stopButton.Width;
                _startButton.Left = _stopButton.Left - 10 - _startButton.Width;
                _statusLabel.Left = _startButton.Left;
                _hardwareLabel.Width = Math.Max(240, _startButton.Left - 34);
            };

            Panel body = new Panel
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(16),
                BackColor = BackgroundColor,
                AutoScroll = true
            };
            TableLayoutPanel layout = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                ColumnCount = 1,
                RowCount = 5,
                Padding = new Padding(0),
                Margin = new Padding(0),
                BackColor = BackgroundColor
            };
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 96));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 340));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 164));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 272));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 126));

            TableLayoutPanel summary = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 6,
                Margin = new Padding(0, 0, 0, 8),
                BackColor = BackgroundColor
            };
            for (int i = 0; i < 6; i++)
                summary.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 16.66f));
            Label tempSubtitle;
            _temperatureValueLabel = MakeSummaryCard(summary, "温度源", "等待识别", "-- °C", out tempSubtitle);
            _temperatureSubtitleLabel = tempSubtitle;
            _cpuValueLabel = MakeSummaryCard(summary, "CPU 使用率", "整机", "--%");
            _memoryValueLabel = MakeSummaryCard(summary, "内存使用", "物理内存", "-- / -- GB");
            _gpuMemoryValueLabel = MakeSummaryCard(summary, "显卡显存", "NVIDIA VRAM", "-- / -- GB");
            _targetValueLabel = MakeSummaryCard(summary, "目标占空比", "当前温控输出", "--%");
            _modeValueLabel = MakeSummaryCard(summary, "控制状态", "机箱 1 / 2 / 3 可温控", "仅监控");
            _temperatureValueLabel.Font = new Font("Microsoft YaHei UI", 19, FontStyle.Bold);
            _cpuValueLabel.Font = new Font("Microsoft YaHei UI", 16, FontStyle.Regular);
            _memoryValueLabel.Font = new Font("Microsoft YaHei UI", 14, FontStyle.Regular);
            _gpuMemoryValueLabel.Font = new Font("Microsoft YaHei UI", 14, FontStyle.Regular);
            _targetValueLabel.Font = new Font("Microsoft YaHei UI", 15, FontStyle.Regular);
            _modeValueLabel.Font = new Font("Microsoft YaHei UI", 15, FontStyle.Regular);
            layout.Controls.Add(summary, 0, 0);

            layout.Controls.Add(BuildFanCard(), 0, 1);

            Panel chartCard = MakeCard("实时历史", "当前温度源与目标占空比", out _chartSubtitleLabel);
            _historyChart.Dock = DockStyle.Bottom;
            _historyChart.Height = 100;
            chartCard.Controls.Add(_historyChart);
            layout.Controls.Add(chartCard, 0, 2);

            TableLayoutPanel controls = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 3,
                Margin = new Padding(0, 0, 0, 10),
                BackColor = BackgroundColor
            };
            controls.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 44));
            controls.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 31));
            controls.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25));
            BuildCurveEditor(controls);
            BuildTemperatureSettings(controls);
            BuildProgramSettings(controls);
            layout.Controls.Add(controls, 0, 3);

            Panel logCard = MakeCard("运行日志", "温度传感器失败时自动保持安全占空比；MCP 调用也会记录在这里");
            _logTextBox = new TextBox
            {
                Multiline = true,
                ReadOnly = true,
                ScrollBars = ScrollBars.Vertical,
                Dock = DockStyle.Bottom,
                Height = 62,
                BackColor = InputColor,
                ForeColor = MutedColor,
                BorderStyle = BorderStyle.None,
                Font = new Font("Consolas", 9)
            };
            logCard.Controls.Add(_logTextBox);
            layout.Controls.Add(logCard, 0, 4);

            body.Controls.Add(layout);
            Controls.Add(body);
            Controls.Add(header);
        }

        private Panel BuildFanCard()
        {
            Panel card = MakeCard("风扇识别与控制", "勾选机箱风扇用于温控 / 测试；其余通道只读受保护", out _fanCardSubtitleLabel);
            _fanCardSubtitleLabel.AutoSize = false;
            _fanCardSubtitleLabel.AutoEllipsis = true;
            _fanCardSubtitleLabel.Height = 18;
            _fanCardSubtitleLabel.Width = 760;
            _fanCardSubtitleLabel.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;

            _identifyButton = MakeButton("识别全部风扇", AccentColor, 124);
            _identifyButton.Height = 30;
            _identifyButton.Click += IdentifyButton_Click;
            card.Controls.Add(_identifyButton);

            _fanGrid = new DataGridView
            {
                Name = "FanGrid",
                Location = new Point(17, 56),
                Size = new Size(1200, 236),
                Height = 236,
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
                AllowUserToAddRows = false,
                AllowUserToDeleteRows = false,
                AllowUserToResizeRows = false,
                AllowUserToResizeColumns = false,
                RowHeadersVisible = false,
                MultiSelect = false,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect,
                BackgroundColor = CardColor,
                BorderStyle = BorderStyle.None,
                GridColor = BorderColor,
                CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal,
                ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None,
                EnableHeadersVisualStyles = false,
                AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.None,
                RowTemplate = { Height = 26 },
                ColumnHeadersHeight = 28,
                ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing,
                AlternatingRowsDefaultCellStyle = new DataGridViewCellStyle
                {
                    BackColor = Color.FromArgb(14, 21, 34),
                    ForeColor = TextColor,
                    SelectionBackColor = Color.FromArgb(30, 41, 59),
                    SelectionForeColor = TextColor
                },
                ColumnHeadersDefaultCellStyle = new DataGridViewCellStyle
                {
                    BackColor = Color.FromArgb(13, 20, 33),
                    ForeColor = MutedColor,
                    SelectionBackColor = Color.FromArgb(13, 20, 33),
                    SelectionForeColor = MutedColor,
                    Font = new Font("Microsoft YaHei UI", 9, FontStyle.Bold),
                    Alignment = DataGridViewContentAlignment.MiddleLeft,
                    Padding = new Padding(4, 0, 4, 0)
                },
                DefaultCellStyle = new DataGridViewCellStyle
                {
                    BackColor = CardColor,
                    ForeColor = TextColor,
                    SelectionBackColor = Color.FromArgb(30, 41, 59),
                    SelectionForeColor = TextColor,
                    Font = new Font("Microsoft YaHei UI", 9),
                    Padding = new Padding(4, 0, 4, 0)
                }
            };
            _fanGrid.Columns.Add(new DataGridViewCheckBoxColumn
            {
                Name = "Enabled",
                HeaderText = "参与",
                Width = 48,
                ReadOnly = false,
                SortMode = DataGridViewColumnSortMode.NotSortable
            });
            _fanGrid.Columns.Add(new DataGridViewTextBoxColumn
            {
                Name = "Name",
                HeaderText = "风扇 / 通道",
                AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill,
                FillWeight = 170,
                ReadOnly = true,
                SortMode = DataGridViewColumnSortMode.NotSortable
            });
            _fanGrid.Columns.Add(new DataGridViewTextBoxColumn
            {
                Name = "Group",
                HeaderText = "类型",
                Width = 74,
                ReadOnly = true,
                SortMode = DataGridViewColumnSortMode.NotSortable
            });
            _fanGrid.Columns.Add(new DataGridViewTextBoxColumn
            {
                Name = "Rpm",
                HeaderText = "转速",
                Width = 92,
                ReadOnly = true,
                SortMode = DataGridViewColumnSortMode.NotSortable
            });
            _fanGrid.Columns.Add(new DataGridViewTextBoxColumn
            {
                Name = "Duty",
                HeaderText = "占空比",
                Width = 80,
                ReadOnly = true,
                SortMode = DataGridViewColumnSortMode.NotSortable
            });
            _fanGrid.Columns.Add(new DataGridViewTextBoxColumn
            {
                Name = "Mode",
                HeaderText = "控制模式",
                Width = 98,
                ReadOnly = true,
                SortMode = DataGridViewColumnSortMode.NotSortable
            });
            _fanGrid.Columns.Add(new DataGridViewTextBoxColumn
            {
                Name = "State",
                HeaderText = "状态",
                AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill,
                FillWeight = 130,
                ReadOnly = true,
                SortMode = DataGridViewColumnSortMode.NotSortable
            });
            _fanGrid.CurrentCellDirtyStateChanged += (sender, args) =>
            {
                if (_fanGrid.IsCurrentCellDirty && _fanGrid.CurrentCell != null && _fanGrid.CurrentCell.ColumnIndex == ColEnabled)
                    _fanGrid.CommitEdit(DataGridViewDataErrorContexts.Commit);
            };
            _fanGrid.CellValueChanged += FanGrid_CellValueChanged;
            _fanGrid.DataError += (sender, args) => { args.ThrowException = false; };
            card.Controls.Add(_fanGrid);

            Label testDutyLabel = new Label { Text = "测试占空比", ForeColor = MutedColor, AutoSize = true, Location = new Point(18, 304) };
            _testDutyNumeric = new NumericUpDown
            {
                Minimum = 0,
                Maximum = 100,
                Value = 70,
                DecimalPlaces = 0,
                Width = 56,
                Location = new Point(92, 300),
                BackColor = InputColor,
                ForeColor = TextColor,
                BorderStyle = BorderStyle.FixedSingle
            };
            Label percentLabel = new Label { Text = "%", ForeColor = MutedColor, AutoSize = true, Location = new Point(152, 304) };
            Label durationLabel = new Label { Text = "时长", ForeColor = MutedColor, AutoSize = true, Location = new Point(180, 304) };
            _testDurationNumeric = new NumericUpDown
            {
                Minimum = 5,
                Maximum = 120,
                Value = 20,
                DecimalPlaces = 0,
                Width = 56,
                Location = new Point(216, 300),
                BackColor = InputColor,
                ForeColor = TextColor,
                BorderStyle = BorderStyle.FixedSingle
            };
            Label secondsLabel = new Label { Text = "秒", ForeColor = MutedColor, AutoSize = true, Location = new Point(276, 304) };
            _testStartButton = MakeButton("测试所选风扇", AccentColor, 112);
            _testStartButton.Location = new Point(306, 298);
            _testStartButton.Height = 30;
            _testStartButton.Click += TestStartButton_Click;
            _testStopButton = MakeButton("停止测试", OrangeColor, 86);
            _testStopButton.Location = new Point(426, 298);
            _testStopButton.Height = 30;
            _testStopButton.Click += TestStopButton_Click;
            _testStatusLabel = new Label
            {
                Text = "测试空闲（到时自动恢复 BIOS）",
                ForeColor = MutedColor,
                AutoSize = true,
                Location = new Point(540, 304)
            };
            card.Controls.Add(testDutyLabel);
            card.Controls.Add(_testDutyNumeric);
            card.Controls.Add(percentLabel);
            card.Controls.Add(durationLabel);
            card.Controls.Add(_testDurationNumeric);
            card.Controls.Add(secondsLabel);
            card.Controls.Add(_testStartButton);
            card.Controls.Add(_testStopButton);
            card.Controls.Add(_testStatusLabel);

            card.Resize += (sender, args) =>
            {
                _identifyButton.Left = Math.Max(16, card.ClientSize.Width - _identifyButton.Width - 16);
                _identifyButton.Top = 14;
                _fanCardSubtitleLabel.Width = Math.Max(180, card.ClientSize.Width - 180);
                _fanGrid.Width = Math.Max(220, card.ClientSize.Width - 34);
                _testStatusLabel.Left = Math.Max(540, card.ClientSize.Width - _testStatusLabel.Width - 18);
            };
            return card;
        }

        private void BuildCurveEditor(TableLayoutPanel parent)
        {
            Panel card = MakeCard("温度曲线", "格式：温度:占空比，多个节点用空格分隔");
            Button quiet = MakeButton("安静", MutedColor, 72);
            quiet.Location = new Point(18, 58);
            quiet.Height = 28;
            quiet.Click += (sender, args) => ApplyCurvePreset("30:30 50:35 65:50 75:75 85:100", "安静");
            Button balanced = MakeButton("均衡", AccentColor, 72);
            balanced.Location = new Point(96, 58);
            balanced.Height = 28;
            balanced.Click += (sender, args) => ApplyCurvePreset("30:30 45:40 55:50 65:70 75:90 85:100", "均衡");
            Button performance = MakeButton("性能", PurpleColor, 72);
            performance.Location = new Point(174, 58);
            performance.Height = 28;
            performance.Click += (sender, args) => ApplyCurvePreset("30:40 40:50 50:70 60:85 70:100", "性能");
            _curveTextBox = new TextBox
            {
                Multiline = true,
                AcceptsReturn = true,
                ScrollBars = ScrollBars.Vertical,
                Font = new Font("Consolas", 10),
                BackColor = InputColor,
                ForeColor = TextColor,
                BorderStyle = BorderStyle.FixedSingle,
                Location = new Point(18, 94),
                Width = 480,
                Height = 94,
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
            };
            Button apply = MakeButton("应用曲线", AccentColor, 104);
            apply.Location = new Point(18, 198);
            apply.Click += ApplyCurveButton_Click;
            Button reset = MakeButton("恢复均衡", MutedColor, 96);
            reset.Location = new Point(130, 198);
            reset.Click += ResetCurveButton_Click;
            Label hint = new Label
            {
                Text = "节点温度须严格递增；修改后即时生效。",
                ForeColor = MutedColor,
                AutoSize = false,
                Width = 250,
                Height = 34,
                Location = new Point(236, 198),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
            };
            card.Controls.Add(quiet);
            card.Controls.Add(balanced);
            card.Controls.Add(performance);
            card.Controls.Add(_curveTextBox);
            card.Controls.Add(apply);
            card.Controls.Add(reset);
            card.Controls.Add(hint);
            card.Resize += (sender, args) =>
            {
                _curveTextBox.Width = Math.Max(260, card.ClientSize.Width - 36);
                hint.Width = Math.Max(120, card.ClientSize.Width - 254);
            };
            parent.Controls.Add(card);
        }

        private void BuildTemperatureSettings(TableLayoutPanel parent)
        {
            Panel card = MakeCard("温控设置", "温度源、控制方式与安全参数");
            Label sourceLabel = new Label { Text = "温度源", ForeColor = MutedColor, AutoSize = true, Location = new Point(18, 58) };
            _temperatureSourceCombo = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                BackColor = InputColor,
                ForeColor = TextColor,
                FlatStyle = FlatStyle.Flat,
                Location = new Point(18, 80),
                Width = 300,
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
            };
            _temperatureSourceCombo.SelectedIndexChanged += TemperatureSourceCombo_SelectedIndexChanged;
            Label strategyLabel = new Label { Text = "控制方式", ForeColor = MutedColor, AutoSize = true, Location = new Point(18, 118) };
            _strategyCombo = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                BackColor = InputColor,
                ForeColor = TextColor,
                FlatStyle = FlatStyle.Flat,
                Location = new Point(88, 112),
                Width = 112
            };
            _strategyCombo.Items.Add(new ComboItem<ControlStrategy>("温度曲线", ControlStrategy.Curve));
            _strategyCombo.Items.Add(new ComboItem<ControlStrategy>("固定占空比", ControlStrategy.FixedDuty));
            _strategyCombo.SelectedIndexChanged += StrategyCombo_SelectedIndexChanged;
            Label fixedLabel = new Label { Text = "固定", ForeColor = MutedColor, AutoSize = true, Location = new Point(210, 118) };
            _fixedDutyNumeric = new NumericUpDown
            {
                Minimum = 0,
                Maximum = 100,
                DecimalPlaces = 0,
                Width = 56,
                Location = new Point(248, 113),
                BackColor = InputColor,
                ForeColor = TextColor,
                BorderStyle = BorderStyle.FixedSingle
            };
            _fixedDutyNumeric.ValueChanged += FixedDutyNumeric_ValueChanged;
            Label fixedUnit = new Label { Text = "%", ForeColor = MutedColor, AutoSize = true, Location = new Point(308, 118) };
            AddNumericRow(card, "降温滞回", "°C", 0, 15, 3, ref _hysteresisNumeric, 148);
            AddNumericRow(card, "刷新间隔", "秒", 1, 30, 2, ref _intervalNumeric, 176);
            AddNumericRow(card, "安全占空比", "%", 30, 100, 70, ref _failsafeNumeric, 204);
            card.Controls.Add(sourceLabel);
            card.Controls.Add(_temperatureSourceCombo);
            card.Controls.Add(strategyLabel);
            card.Controls.Add(_strategyCombo);
            card.Controls.Add(fixedLabel);
            card.Controls.Add(_fixedDutyNumeric);
            card.Controls.Add(fixedUnit);
            card.Resize += (sender, args) =>
            {
                _temperatureSourceCombo.Width = Math.Max(180, card.ClientSize.Width - 36);
            };
            parent.Controls.Add(card);
        }

        private void BuildProgramSettings(TableLayoutPanel parent)
        {
            Panel card = MakeCard("启动与 MCP", "开机自启、安全与本地接口");
            _autoStartCheck = new CheckBox
            {
                Text = "开机自动启动（写入当前用户启动项）",
                ForeColor = TextColor,
                AutoSize = true,
                Location = new Point(18, 56)
            };
            _autoStartCheck.CheckedChanged += AutoStartCheck_CheckedChanged;
            _autoControlCheck = new CheckBox
            {
                Text = "开机自启后自动开始温控",
                ForeColor = TextColor,
                AutoSize = true,
                Location = new Point(18, 84)
            };
            _autoControlCheck.CheckedChanged += AutoControlCheck_CheckedChanged;
            _mcpCheck = new CheckBox
            {
                Text = "启用本地 MCP 服务（仅 127.0.0.1）",
                ForeColor = TextColor,
                AutoSize = true,
                Location = new Point(18, 112)
            };
            _mcpCheck.CheckedChanged += McpCheck_CheckedChanged;
            Label portLabel = new Label
            {
                Text = "MCP 端口",
                ForeColor = MutedColor,
                AutoSize = true,
                Location = new Point(18, 146)
            };
            _mcpPortNumeric = new NumericUpDown
            {
                Minimum = 1024,
                Maximum = 65535,
                DecimalPlaces = 0,
                Width = 82,
                Location = new Point(94, 142),
                BackColor = InputColor,
                ForeColor = TextColor,
                BorderStyle = BorderStyle.FixedSingle
            };
            _mcpPortNumeric.ValueChanged += McpPortNumeric_ValueChanged;
            _mcpStatusLabel = new Label
            {
                Text = "MCP 服务尚未启动",
                ForeColor = MutedColor,
                AutoSize = false,
                Location = new Point(18, 174),
                Width = 270,
                Height = 38,
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
            };
            Label hint = new Label
            {
                Text = "stdio: LocalFanControl.exe --mcp",
                ForeColor = MutedColor,
                AutoSize = false,
                AutoEllipsis = true,
                Location = new Point(18, 218),
                Width = 270,
                Height = 20,
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
            };
            card.Controls.Add(_autoStartCheck);
            card.Controls.Add(_autoControlCheck);
            card.Controls.Add(_mcpCheck);
            card.Controls.Add(portLabel);
            card.Controls.Add(_mcpPortNumeric);
            card.Controls.Add(_mcpStatusLabel);
            card.Controls.Add(hint);
            card.Resize += (sender, args) =>
            {
                _mcpStatusLabel.Width = Math.Max(160, card.ClientSize.Width - 36);
                hint.Width = Math.Max(160, card.ClientSize.Width - 36);
            };
            parent.Controls.Add(card);
        }

        private Label MakeSummaryCard(TableLayoutPanel parent, string title, string subtitle, string initial)
        {
            Label subtitleLabel;
            return MakeSummaryCard(parent, title, subtitle, initial, out subtitleLabel);
        }

        private Label MakeSummaryCard(TableLayoutPanel parent, string title, string subtitle, string initial, out Label subtitleLabel)
        {
            Panel card = new Panel
            {
                Dock = DockStyle.Fill,
                Margin = new Padding(0, 0, 8, 0),
                BackColor = CardColor,
                Padding = new Padding(14, 12, 14, 12)
            };
            Label titleLabel = new Label
            {
                Text = title,
                Font = new Font("Microsoft YaHei UI", 10, FontStyle.Bold),
                ForeColor = TextColor,
                AutoSize = true,
                Location = new Point(16, 7)
            };
            subtitleLabel = new Label
            {
                Text = subtitle,
                Font = new Font("Microsoft YaHei UI", 8.25F, FontStyle.Regular),
                ForeColor = MutedColor,
                AutoSize = false,
                AutoEllipsis = true,
                Location = new Point(17, 28),
                Size = new Size(160, 16)
            };
            Label value = new Label
            {
                Text = initial,
                Font = new Font("Microsoft YaHei UI", 18, FontStyle.Bold),
                ForeColor = AccentColor,
                AutoSize = false,
                AutoEllipsis = true,
                Location = new Point(18, 45),
                Size = new Size(160, 41),
                TextAlign = ContentAlignment.MiddleLeft,
                UseCompatibleTextRendering = false
            };
            card.Controls.Add(titleLabel);
            card.Controls.Add(subtitleLabel);
            card.Controls.Add(value);
            Label subtitleLabel1 = subtitleLabel;
            card.Resize += (sender, args) =>
            {
                int width = Math.Max(40, card.ClientSize.Width - 34);
                subtitleLabel1.Width = width;
                value.Width = width;
            };
            parent.Controls.Add(card);
            return value;
        }

        private void AddNumericRow(Panel card, string labelText, string unit, decimal minimum, decimal maximum, decimal value, ref NumericUpDown target, int y)
        {
            Label label = new Label
            {
                Text = labelText,
                ForeColor = MutedColor,
                AutoSize = true,
                Location = new Point(18, y + 5)
            };
            target = new NumericUpDown
            {
                Minimum = minimum,
                Maximum = maximum,
                Value = value,
                DecimalPlaces = 0,
                Width = 76,
                Location = new Point(126, y),
                BackColor = InputColor,
                ForeColor = TextColor,
                BorderStyle = BorderStyle.FixedSingle
            };
            Label unitLabel = new Label
            {
                Text = unit,
                ForeColor = MutedColor,
                AutoSize = true,
                Location = new Point(212, y + 5)
            };
            target.ValueChanged += SettingNumeric_ValueChanged;
            card.Controls.Add(label);
            card.Controls.Add(target);
            card.Controls.Add(unitLabel);
        }

        private Panel MakeCard(string title, string subtitle)
        {
            Label ignored;
            return MakeCard(title, subtitle, out ignored);
        }

        private Panel MakeCard(string title, string subtitle, out Label subtitleLabel)
        {
            Panel card = new Panel
            {
                Dock = DockStyle.Fill,
                Margin = new Padding(0, 0, 8, 0),
                BackColor = CardColor,
                Padding = new Padding(14, 12, 14, 12)
            };
            Label titleLabel = new Label
            {
                Text = title,
                Font = new Font("Microsoft YaHei UI", 11, FontStyle.Bold),
                ForeColor = TextColor,
                AutoSize = true,
                Location = new Point(16, 12)
            };
            subtitleLabel = new Label
            {
                Text = subtitle,
                ForeColor = MutedColor,
                AutoSize = true,
                Location = new Point(17, 36)
            };
            card.Controls.Add(titleLabel);
            card.Controls.Add(subtitleLabel);
            return card;
        }

        private static Button MakeButton(string text, Color color, int width)
        {
            Button button = new Button
            {
                Text = text,
                Width = width,
                Height = 32,
                FlatStyle = FlatStyle.Flat,
                BackColor = color,
                ForeColor = Color.FromArgb(8, 15, 25),
                Font = new Font("Microsoft YaHei UI", 9, FontStyle.Bold),
                Cursor = Cursors.Hand
            };
            button.FlatAppearance.BorderSize = 0;
            return button;
        }

        private void BuildTrayMenu()
        {
            ContextMenuStrip menu = new ContextMenuStrip();
            ToolStripMenuItem open = new ToolStripMenuItem("打开主界面");
            open.Click += (sender, args) => ShowFromTray();
            ToolStripMenuItem exit = new ToolStripMenuItem("退出并恢复 BIOS");
            exit.Click += (sender, args) => Close();
            menu.Items.Add(open);
            menu.Items.Add(exit);
            _trayIcon.ContextMenuStrip = menu;
            _trayIcon.DoubleClick += (sender, args) => ShowFromTray();
        }

        private void LoadConfiguration()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_logPath));
            try
            {
                _config = AppConfig.Load(_configPath);
                bool registryEnabled = StartupManager.IsEnabled();
                if (_config.AutoStart != registryEnabled)
                {
                    _config.AutoStart = registryEnabled;
                    _config.Save(_configPath);
                }
            }
            catch (Exception ex)
            {
                _config = new AppConfig();
                Log("配置加载失败，已使用默认值：" + ex.Message);
            }

            _loadingUi = true;
            _curveTextBox.Text = CurveMath.Format(_config.Curve);
            _hysteresisNumeric.Value = (decimal)_config.Hysteresis;
            _intervalNumeric.Value = _config.IntervalSeconds;
            _failsafeNumeric.Value = (decimal)_config.FailsafeDuty;
            _fixedDutyNumeric.Value = (decimal)_config.FixedDuty;
            _autoStartCheck.Checked = _config.AutoStart;
            _autoControlCheck.Checked = _config.AutoControl;
            _mcpCheck.Checked = _config.McpEnabled;
            _mcpPortNumeric.Value = _config.McpPort;
            for (int i = 0; i < _strategyCombo.Items.Count; i++)
            {
                var item = _strategyCombo.Items[i] as ComboItem<ControlStrategy>;
                if (item != null && item.Value == _config.Strategy)
                {
                    _strategyCombo.SelectedIndex = i;
                    break;
                }
            }
            _fixedDutyNumeric.Enabled = _config.Strategy == ControlStrategy.FixedDuty;
            _timer.Interval = _config.IntervalSeconds * 1000;
            _loadingUi = false;
        }

        private void InitializeHardware()
        {
            try
            {
                _hardware = new FanHardware();
                _hardware.Open();
                _controller = new FanController(_hardware, _config);
                _testSession = new FanTestSession(_hardware);
                HardwareSnapshot snapshot = _hardware.Update();
                ResolveTemperatureSelection(snapshot, true);
                UpdateSnapshot(snapshot);
                Log(_hardware.StatusMessage);
                if (!_hardware.CanControl)
                    Log("为避免误控，写入功能保持禁用。");
            }
            catch (Exception ex)
            {
                _hardware = null;
                _controller = null;
                _testSession = null;
                _statusLabel.Text = "硬件初始化失败";
                _statusLabel.ForeColor = RedColor;
                Log("硬件初始化失败：" + ex.Message);
            }
        }

        private void ResolveTemperatureSelection(HardwareSnapshot snapshot, bool save)
        {
            if (snapshot == null)
                return;
            string previous = _config.TemperatureSource;
            if (snapshot.FindTemperature(_config.TemperatureSource) != null)
                return;
            string fallback = snapshot.DefaultTemperatureSourceId;
            if (string.IsNullOrEmpty(fallback) && snapshot.Temperatures.Count > 0)
                fallback = snapshot.Temperatures[0].Id;
            _config.TemperatureSource = fallback ?? "";
            if (!string.IsNullOrEmpty(previous) && !string.Equals(previous, _config.TemperatureSource, StringComparison.Ordinal))
            {
                TemperatureReading fallbackReading = snapshot.FindTemperature(_config.TemperatureSource);
                Log("原温度源不可用，已切换为：" + (fallbackReading != null ? fallbackReading.DisplayName : "未找到"));
            }
            else if (string.IsNullOrEmpty(previous) && !string.IsNullOrEmpty(_config.TemperatureSource))
            {
                TemperatureReading fallbackReading = snapshot.FindTemperature(_config.TemperatureSource);
                if (fallbackReading != null)
                    Log("默认温度源：" + fallbackReading.DisplayName);
            }
            if (save)
            {
                try
                {
                    _config.Save(_configPath);
                }
                catch (Exception ex)
                {
                    Log("保存温度源设置失败：" + ex.Message);
                }
            }
        }

        private void StartMcpServer()
        {
            if (_config.McpEnabled)
                StartMcpServerCore();
            else
                UpdateMcpStatus("MCP 服务已关闭", MutedColor);
        }

        private void StartMcpServerCore()
        {
            if (_mcpServer != null && _mcpServer.IsRunning)
            {
                UpdateMcpStatus("MCP 已监听 127.0.0.1:" + _mcpServer.Port, GreenColor);
                return;
            }
            try
            {
                _mcpServer = new McpHttpServer(HandleMcpRequest, McpProtocol.ServerVersion);
                _mcpServer.Start(_config.McpPort);
                UpdateMcpStatus("MCP 已监听 127.0.0.1:" + _mcpServer.Port + Environment.NewLine + "POST /mcp · GET /health", GreenColor);
                Log("MCP 服务已启动：127.0.0.1:" + _mcpServer.Port);
            }
            catch (Exception ex)
            {
                StopMcpServerCore();
                UpdateMcpStatus("MCP 启动失败：" + ex.Message, RedColor);
                Log("MCP 服务启动失败：" + ex.Message);
            }
        }

        private void StopMcpServerCore()
        {
            if (_mcpServer != null)
            {
                try
                {
                    _mcpServer.Dispose();
                }
                catch
                {
                }
                _mcpServer = null;
            }
        }

        private void UpdateMcpStatus(string text, Color color)
        {
            if (_mcpStatusLabel == null)
                return;
            _mcpStatusLabel.Text = text;
            _mcpStatusLabel.ForeColor = color;
        }

        private string HandleMcpRequest(string body)
        {
            try
            {
                if (IsDisposed || !IsHandleCreated)
                    return McpProtocol.CreateTransportError(body, "界面正在关闭或不可用。");
                if (InvokeRequired)
                    return (string)Invoke(new Func<string, string>(HandleMcpRequest), body);
                return McpProtocol.Handle(body, ExecuteMcpTool);
            }
            catch (Exception ex)
            {
                string error = McpProtocol.CreateTransportError(body, "MCP 调用失败：" + ex.Message);
                return error ?? "";
            }
        }

        private object ExecuteMcpTool(string name, Dictionary<string, object> args)
        {
            switch (name)
            {
                case "get_status":
                    RefreshFromHardware();
                    return BuildStatusObject();
                case "identify_fans":
                    IdentifyFansCore();
                    return BuildStatusObject();
                case "list_temperature_sources":
                    RefreshFromHardware();
                    return BuildTemperatureSourcesObject();
                case "set_temperature_source":
                    SetTemperatureSourceCore(McpArgs.GetString(args, "sourceId", true));
                    return BuildStatusObject();
                case "set_control_mode":
                    SetControlModeCore(McpArgs.GetString(args, "mode", true), args, false);
                    return BuildStatusObject();
                case "set_curve":
                    ApplyCurveCore(McpArgs.GetString(args, "curve", true), "MCP");
                    return BuildStatusObject();
                case "set_fan_selection":
                    int[] channels = McpArgs.GetOptionalIntArray(args, "channels");
                    if (channels == null)
                        throw new ArgumentException("缺少参数：channels");
                    SetFanSelectionCore(channels);
                    return BuildStatusObject();
                case "update_settings":
                    UpdateSettingsCore(args);
                    return BuildStatusObject();
                case "start_control":
                    StartControllerCore();
                    return BuildStatusObject();
                case "stop_control":
                    StopControllerCore();
                    return BuildStatusObject();
                case "test_fans":
                    double duty = McpArgs.GetDouble(args, "duty", true);
                    int duration = McpArgs.GetInt(args, "durationSeconds", 20, false);
                    int[] testChannels = McpArgs.GetOptionalIntArray(args, "channels");
                    StartTestCore(testChannels, duty, duration, "MCP");
                    return BuildStatusObject();
                case "stop_test":
                    StopTestCore();
                    return BuildStatusObject();
                case "restore_bios":
                    RestoreBiosCore();
                    return BuildStatusObject();
                default:
                    throw new InvalidOperationException("未知工具：" + name);
            }
        }

        private void RefreshFromHardware()
        {
            if (_hardware == null || _controller == null)
                throw new InvalidOperationException("硬件尚未就绪。");
            HardwareSnapshot snapshot = _controller.Tick();
            UpdateSnapshot(snapshot);
        }

        private Dictionary<string, object> BuildStatusObject()
        {
            HardwareSnapshot snapshot = _lastSnapshot;
            if (snapshot == null)
                throw new InvalidOperationException("尚无可用的硬件状态。");
            TemperatureReading selected = snapshot.FindTemperature(_config.TemperatureSource);
            var control = new Dictionary<string, object>
            {
                { "running", _controller != null && _controller.IsRunning },
                { "mode", _config.Strategy == ControlStrategy.FixedDuty ? "fixed" : "curve" },
                { "fixedDuty", Math.Round(_config.FixedDuty, 1) },
                { "curve", CurveMath.Format(_config.Curve) },
                { "hysteresis", _config.Hysteresis },
                { "intervalSeconds", _config.IntervalSeconds },
                { "failsafeDuty", _config.FailsafeDuty },
                { "targetDuty", _controller != null && _controller.IsRunning ? Math.Round(_controller.TargetDuty, 1) : (double?)null },
                { "selectedChannels", _config.EnabledChannels.ToArray() },
                { "selectedFanNames", _config.EnabledChannels.Select(ChannelName).ToArray() },
                { "temperatureSourceId", _config.TemperatureSource },
                { "temperatureSourceName", selected != null ? selected.DisplayName : null },
                { "temperature", selected != null && selected.Value.HasValue ? (double?)Math.Round(selected.Value.Value, 1) : null }
            };
            var test = new Dictionary<string, object>
            {
                { "active", _testSession != null && _testSession.IsActive },
                { "channels", _testSession != null && _testSession.IsActive ? Array.ConvertAll(_testSession.Channels, c => (object)c) : new object[0] },
                { "duty", _testSession != null && _testSession.IsActive ? (double?)_testSession.Duty : null },
                { "remainingSeconds", _testSession != null && _testSession.IsActive ? (int?)_testSession.RemainingSeconds : null }
            };
            var resources = new Dictionary<string, object>
            {
                { "cpuPercent", snapshot.CpuPercent.HasValue ? (double?)Math.Round(snapshot.CpuPercent.Value, 1) : null },
                { "memoryUsedBytes", (long)snapshot.MemoryUsedBytes },
                { "memoryTotalBytes", (long)snapshot.MemoryTotalBytes },
                { "memoryPercent", Math.Round(snapshot.MemoryPercent, 1) },
                { "gpuMemoryUsedBytes", (long)snapshot.GpuMemoryUsedBytes },
                { "gpuMemoryTotalBytes", (long)snapshot.GpuMemoryTotalBytes },
                { "gpuMemoryPercent", Math.Round(snapshot.GpuMemoryPercent, 1) }
            };
            var mcp = new Dictionary<string, object>
            {
                { "enabled", _config.McpEnabled },
                { "listening", _mcpServer != null && _mcpServer.IsRunning },
                { "port", _config.McpPort },
                { "url", "http://127.0.0.1:" + _config.McpPort + "/mcp" }
            };
            var fans = new List<Dictionary<string, object>>();
            foreach (FanReading fan in snapshot.Fans)
            {
                fans.Add(new Dictionary<string, object>
                {
                    { "id", fan.Id },
                    { "channel", fan.Channel.HasValue ? (object)fan.Channel.Value : null },
                    { "name", fan.Name },
                    { "group", fan.Group },
                    { "controllable", fan.Controllable },
                    { "available", fan.Available },
                    { "rpm", (int)Math.Round(fan.Rpm) },
                    { "duty", fan.Duty.HasValue ? (double?)Math.Round(fan.Duty.Value, 1) : null },
                    { "mode", FanModeText(fan) },
                    { "selected", fan.Controllable && fan.Channel.HasValue && _config.EnabledChannels.Contains(fan.Channel.Value) },
                    { "state", FanStateText(fan) }
                });
            }
            var sources = new List<Dictionary<string, object>>();
            foreach (TemperatureReading reading in snapshot.Temperatures)
            {
                sources.Add(new Dictionary<string, object>
                {
                    { "id", reading.Id },
                    { "name", reading.Name },
                    { "group", reading.Group },
                    { "displayName", reading.DisplayName },
                    { "value", reading.Value.HasValue ? (double?)Math.Round(reading.Value.Value, 1) : null },
                    { "selected", string.Equals(reading.Id, _config.TemperatureSource, StringComparison.Ordinal) }
                });
            }
            var hardware = new Dictionary<string, object>
            {
                { "motherboard", snapshot.Motherboard },
                { "gpu", snapshot.GpuName },
                { "chip", snapshot.Chip },
                { "canControl", snapshot.CanControl },
                { "statusMessage", snapshot.StatusMessage },
                { "identifiedFans", snapshot.Fans.Count },
                { "controllableFans", snapshot.Fans.Count(f => f.Controllable) }
            };
            var result = new Dictionary<string, object>
            {
                { "version", McpProtocol.ServerVersion },
                { "hardware", hardware },
                { "control", control },
                { "test", test },
                { "resources", resources },
                { "mcp", mcp },
                { "temperatureSources", sources },
                { "fans", fans },
                { "config", new Dictionary<string, object>
                    {
                        { "autoStart", _config.AutoStart },
                        { "autoControl", _config.AutoControl },
                        { "mcpEnabled", _config.McpEnabled }
                    }
                }
            };
            return result;
        }

        private Dictionary<string, object> BuildTemperatureSourcesObject()
        {
            var list = new List<Dictionary<string, object>>();
            if (_lastSnapshot != null)
            {
                foreach (TemperatureReading reading in _lastSnapshot.Temperatures)
                {
                    list.Add(new Dictionary<string, object>
                    {
                        { "id", reading.Id },
                        { "name", reading.Name },
                        { "group", reading.Group },
                        { "displayName", reading.DisplayName },
                        { "value", reading.Value.HasValue ? (double?)Math.Round(reading.Value.Value, 1) : null },
                        { "selected", string.Equals(reading.Id, _config.TemperatureSource, StringComparison.Ordinal) }
                    });
                }
            }
            return new Dictionary<string, object>
            {
                { "selectedSourceId", _config.TemperatureSource },
                { "defaultSourceId", _lastSnapshot != null ? _lastSnapshot.DefaultTemperatureSourceId : null },
                { "sources", list }
            };
        }

        private void IdentifyFansCore()
        {
            if (_hardware == null)
                throw new InvalidOperationException("硬件尚未就绪。");
            if (_controller != null && _controller.IsRunning)
                throw new InvalidOperationException("温控运行中，请先停止温控再重新识别风扇。");
            if (_testSession != null && _testSession.IsActive)
                throw new InvalidOperationException("风扇测试进行中，请先停止测试再重新识别风扇。");
            _hardware.Rescan();
            HardwareSnapshot snapshot = _hardware.Update();
            ResolveTemperatureSelection(snapshot, true);
            UpdateSnapshot(snapshot);
            int controllableCount = snapshot.Fans.Count(f => f.Controllable);
            Log("重新识别完成：共找到 " + snapshot.Fans.Count + " 路风扇、" + snapshot.Temperatures.Count + " 个温度源；其中 " + controllableCount + " 路机箱风扇可控制。");
        }

        private void SetTemperatureSourceCore(string sourceId)
        {
            RefreshFromHardware();
            TemperatureReading reading = _lastSnapshot.FindTemperature(sourceId);
            if (reading == null)
                throw new ArgumentException("未知温度源：" + sourceId);
            _config.TemperatureSource = reading.Id;
            _config.Validate();
            _config.Save(_configPath);
            SyncTemperatureSourceCombo(_lastSnapshot);
            if (_controller != null)
                _controller.ResetTracking();
            Log("温度源已切换为：" + reading.DisplayName);
        }

        private void SetControlModeCore(string mode, Dictionary<string, object> args, bool fromUi)
        {
            ControlStrategy strategy;
            if (string.Equals(mode, "curve", StringComparison.OrdinalIgnoreCase))
                strategy = ControlStrategy.Curve;
            else if (string.Equals(mode, "fixed", StringComparison.OrdinalIgnoreCase))
                strategy = ControlStrategy.FixedDuty;
            else
                throw new ArgumentException("mode 只能是 curve 或 fixed。");

            double fixedDuty = _config.FixedDuty;
            if (strategy == ControlStrategy.FixedDuty)
            {
                if (args == null || !args.ContainsKey("duty") || args["duty"] == null)
                    throw new ArgumentException("固定占空比模式需要提供 duty（0-100）。");
                fixedDuty = McpArgs.GetDouble(args, "duty", true);
            }
            else if (args != null && args.ContainsKey("duty") && args["duty"] != null)
            {
                fixedDuty = McpArgs.GetDouble(args, "duty", false);
            }
            if (double.IsNaN(fixedDuty) || fixedDuty < 0 || fixedDuty > 100)
                throw new ArgumentOutOfRangeException("duty", "固定占空比必须在 0 到 100% 之间。");

            _config.Strategy = strategy;
            _config.FixedDuty = fixedDuty;
            _config.Validate();
            _config.Save(_configPath);
            _loadingUi = true;
            for (int i = 0; i < _strategyCombo.Items.Count; i++)
            {
                var item = _strategyCombo.Items[i] as ComboItem<ControlStrategy>;
                if (item != null && item.Value == strategy)
                {
                    _strategyCombo.SelectedIndex = i;
                    break;
                }
            }
            _fixedDutyNumeric.Value = (decimal)Math.Round(fixedDuty);
            _fixedDutyNumeric.Enabled = strategy == ControlStrategy.FixedDuty;
            _loadingUi = false;
            if (_controller != null)
                _controller.ResetTracking();
            Log("控制方式已切换为：" + (strategy == ControlStrategy.FixedDuty ? "固定占空比 " + fixedDuty.ToString("0.#") + "%" : "温度曲线"));
        }

        private void ApplyCurveCore(string text, string sourceLabel)
        {
            List<CurvePoint> points = CurveMath.Parse(text);
            _config.Curve = points;
            _config.Validate();
            _config.Save(_configPath);
            _loadingUi = true;
            _curveTextBox.Text = CurveMath.Format(points);
            _loadingUi = false;
            if (_controller != null)
                _controller.ResetTracking();
            Log("温度曲线已应用" + (string.IsNullOrEmpty(sourceLabel) ? "" : "（" + sourceLabel + "）") + "。");
        }

        private void SetFanSelectionCore(int[] channels)
        {
            if (_controller != null && _controller.IsRunning)
                throw new InvalidOperationException("温控运行中，请先停止温控再修改参与风扇。");
            if (_testSession != null && _testSession.IsActive)
                throw new InvalidOperationException("风扇测试进行中，请先停止测试再修改参与风扇。");
            List<int> normalized = FanPolicy.NormalizeChannels(channels);
            _config.EnabledChannels = normalized;
            _config.Validate();
            _config.Save(_configPath);
            SyncGridSelectionFromConfig();
            UpdateFanSelectionSummary();
            UpdateButtons();
            Log("参与温控/测试的机箱风扇已更新为：" + string.Join("、", normalized.Select(ChannelName)));
        }

        private void UpdateSettingsCore(Dictionary<string, object> args)
        {
            double oldHysteresis = _config.Hysteresis;
            int oldInterval = _config.IntervalSeconds;
            double oldFailsafe = _config.FailsafeDuty;
            try
            {
                if (args != null && args.ContainsKey("hysteresis") && args["hysteresis"] != null)
                    _config.Hysteresis = McpArgs.GetDouble(args, "hysteresis", true);
                if (args != null && args.ContainsKey("intervalSeconds") && args["intervalSeconds"] != null)
                    _config.IntervalSeconds = McpArgs.GetInt(args, "intervalSeconds", _config.IntervalSeconds, true);
                if (args != null && args.ContainsKey("failsafeDuty") && args["failsafeDuty"] != null)
                    _config.FailsafeDuty = McpArgs.GetDouble(args, "failsafeDuty", true);
                _config.Validate();
                _config.Save(_configPath);
            }
            catch
            {
                _config.Hysteresis = oldHysteresis;
                _config.IntervalSeconds = oldInterval;
                _config.FailsafeDuty = oldFailsafe;
                throw;
            }
            _loadingUi = true;
            _hysteresisNumeric.Value = (decimal)_config.Hysteresis;
            _intervalNumeric.Value = _config.IntervalSeconds;
            _failsafeNumeric.Value = (decimal)_config.FailsafeDuty;
            _loadingUi = false;
            _timer.Interval = _config.IntervalSeconds * 1000;
            Log("安全参数已更新：滞回 " + _config.Hysteresis + "°C，间隔 " + _config.IntervalSeconds + " 秒，安全占空比 " + _config.FailsafeDuty + "%。");
        }

        private void StartControllerCore()
        {
            if (_hardware == null || _controller == null)
                throw new InvalidOperationException("硬件尚未就绪，无法启动温控。");
            if (_testSession != null && _testSession.IsActive)
                throw new InvalidOperationException("风扇测试进行中，请先停止测试。");
            HardwareSnapshot snapshot = _hardware.Update();
            ResolveTemperatureSelection(snapshot, true);
            _config.Validate();
            FanPolicy.NormalizeChannels(_config.EnabledChannels);
            TemperatureReading reading = snapshot.FindTemperature(_config.TemperatureSource);
            if (reading == null)
                throw new InvalidOperationException("请选择可用的温度源。");
            _controller.Start();
            HardwareSnapshot updated = _controller.Tick();
            UpdateSnapshot(updated);
            Log("温控已启动：温度源“" + reading.DisplayName + "”；方式 " + (_config.Strategy == ControlStrategy.FixedDuty ? "固定 " + _config.FixedDuty.ToString("0.#") + "%" : "温度曲线") + "；写入 " + string.Join("、", _config.EnabledChannels.Select(ChannelName)) + "。");
        }

        private void StopControllerCore()
        {
            if (_controller == null)
                return;
            bool wasRunning = _controller.IsRunning;
            _controller.Stop();
            if (wasRunning)
                Log("温控已停止，已选机箱风扇已交还 BIOS 自动模式。");
            if (_hardware != null)
                UpdateSnapshot(_hardware.Update());
        }

        private void StartTestCore(int[] channels, double duty, int durationSeconds, string sourceLabel)
        {
            if (_hardware == null || _testSession == null)
                throw new InvalidOperationException("硬件尚未就绪，无法测试。");
            if (_controller != null && _controller.IsRunning)
                throw new InvalidOperationException("温控运行中，请先停止温控再开始测试。");
            int[] targetChannels = channels == null ? _config.EnabledChannels.ToArray() : channels;
            _testSession.Start(targetChannels, duty, durationSeconds);
            _testTimer.Start();
            Log("开始风扇测试" + (string.IsNullOrEmpty(sourceLabel) ? "" : "（" + sourceLabel + "）") + "：" + string.Join("、", _testSession.Channels.Select(ChannelName)) + " → " + duty.ToString("0.#") + "%，持续 " + durationSeconds + " 秒。");
            UpdateTestStatusLabel();
            HardwareSnapshot snapshot = _hardware.Update();
            UpdateSnapshot(snapshot);
        }

        private void StopTestCore()
        {
            if (_testSession == null || !_testSession.IsActive)
                return;
            _testSession.Stop();
            _testTimer.Stop();
            Log("风扇测试已停止，测试通道已交还 BIOS 自动模式。");
            UpdateTestStatusLabel();
            if (_hardware != null)
                UpdateSnapshot(_hardware.Update());
        }

        private void RestoreBiosCore()
        {
            if (_hardware == null)
                return;
            if (_controller != null && _controller.IsRunning)
                _controller.Stop();
            if (_testSession != null && _testSession.IsActive)
            {
                _testSession.Stop();
                _testTimer.Stop();
            }
            if (_hardware.CanControl)
                _hardware.RestoreChassisDefaults();
            Log("已停止温控/测试，三路机箱风扇均已交还 BIOS 自动模式。");
            UpdateTestStatusLabel();
            UpdateSnapshot(_hardware.Update());
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            Log("程序已启动，当前仅监控；点击“启动温控”或“测试所选风扇”后才会写入已选机箱风扇。");
            if (_startHidden && _config.AutoControl && _hardware != null && _hardware.CanControl)
            {
                try
                {
                    StartControllerCore();
                }
                catch (Exception ex)
                {
                    Log("自动温控启动失败：" + ex.Message);
                }
                HideToTray(false);
            }
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (WindowState == FormWindowState.Minimized)
                HideToTray();
        }

        private void Timer_Tick(object sender, EventArgs e)
        {
            if (_hardware == null || _controller == null)
                return;
            try
            {
                HardwareSnapshot snapshot = _controller.Tick();
                UpdateSnapshot(snapshot);
                double duty = _controller.IsRunning ? _controller.TargetDuty : AverageDuty(snapshot);
                TemperatureReading selected = snapshot.FindTemperature(_config.TemperatureSource);
                double? selectedTemp = selected != null ? selected.Value : null;
                _historyChart.AddSample(selectedTemp, duty);
                if (_controller.IsRunning && (!selectedTemp.HasValue))
                {
                    if (!_temperatureFailureLogged)
                    {
                        Log("温度源读取失败，已选机箱风扇已切换到安全占空比。");
                        _temperatureFailureLogged = true;
                    }
                }
                else
                {
                    _temperatureFailureLogged = false;
                }
            }
            catch (Exception ex)
            {
                Log("刷新失败：" + ex.Message);
                try
                {
                    if (_controller != null)
                        _controller.Stop();
                    if (_testSession != null && _testSession.IsActive)
                        _testSession.Stop();
                }
                catch (Exception restoreEx)
                {
                    Log("自动恢复失败：" + restoreEx.Message);
                }
                _testTimer.Stop();
                UpdateButtons();
            }
        }

        private void TestTimer_Tick(object sender, EventArgs e)
        {
            if (_testSession == null || !_testSession.IsActive)
            {
                _testTimer.Stop();
                return;
            }
            try
            {
                if (_testSession.ExpireIfDue())
                {
                    _testTimer.Stop();
                    Log("风扇测试已到期结束，测试通道已交还 BIOS 自动模式。");
                    if (_hardware != null)
                        UpdateSnapshot(_hardware.Update());
                    if (_testStatusLabel != null)
                    {
                        _testStatusLabel.Text = "测试已结束，已恢复 BIOS";
                        _testStatusLabel.ForeColor = GreenColor;
                    }
                }
                else
                {
                    UpdateTestStatusLabel();
                }
            }
            catch (Exception ex)
            {
                Log("测试结束恢复失败：" + ex.Message);
                _testTimer.Stop();
                UpdateButtons();
            }
        }

        private void UpdateTestStatusLabel()
        {
            if (_testStatusLabel == null)
                return;
            if (_testSession != null && _testSession.IsActive)
            {
                _testStatusLabel.Text = "测试中：" + _testSession.Duty.ToString("0.#") + "% · 剩余 " + _testSession.RemainingSeconds + " 秒";
                _testStatusLabel.ForeColor = OrangeColor;
            }
            else if (_testStatusLabel.Text.StartsWith("测试中", StringComparison.Ordinal))
            {
                _testStatusLabel.Text = "测试空闲（到时自动恢复 BIOS）";
                _testStatusLabel.ForeColor = MutedColor;
            }
        }

        private void UpdateSnapshot(HardwareSnapshot snapshot)
        {
            if (snapshot == null)
                return;
            _lastSnapshot = snapshot;
            TemperatureReading selected = snapshot.FindTemperature(_config.TemperatureSource);
            if (selected != null)
            {
                _temperatureSubtitleLabel.Text = selected.DisplayName;
                _historyChart.TemperatureLabel = selected.DisplayName;
                _chartSubtitleLabel.Text = "当前温度源：" + selected.DisplayName;
                if (selected.Value.HasValue)
                {
                    double temperature = selected.Value.Value;
                    _temperatureValueLabel.Text = temperature.ToString("0.0") + " °C";
                    _temperatureValueLabel.ForeColor = temperature >= 90 ? RedColor : temperature >= 75 ? OrangeColor : AccentColor;
                }
                else
                {
                    _temperatureValueLabel.Text = "-- °C";
                    _temperatureValueLabel.ForeColor = RedColor;
                }
            }
            else
            {
                _temperatureSubtitleLabel.Text = "未找到温度源";
                _temperatureValueLabel.Text = "-- °C";
                _temperatureValueLabel.ForeColor = RedColor;
                _historyChart.TemperatureLabel = "温度源";
                _chartSubtitleLabel.Text = "当前温度源：未选择";
            }
            SyncTemperatureSourceCombo(snapshot);

            if (snapshot.CpuPercent.HasValue)
            {
                _cpuValueLabel.Text = snapshot.CpuPercent.Value.ToString("0.0") + "%";
                _cpuValueLabel.ForeColor = snapshot.CpuPercent.Value >= 80 ? RedColor : snapshot.CpuPercent.Value >= 50 ? OrangeColor : AccentColor;
            }
            else
            {
                _cpuValueLabel.Text = "--%";
                _cpuValueLabel.ForeColor = MutedColor;
            }
            double usedGb = snapshot.MemoryUsedBytes / (1024.0 * 1024.0 * 1024.0);
            double totalGb = snapshot.MemoryTotalBytes / (1024.0 * 1024.0 * 1024.0);
            _memoryValueLabel.Text = usedGb.ToString("0.0") + " / " + totalGb.ToString("0.0") + " GB";
            _memoryValueLabel.ForeColor = snapshot.MemoryPercent >= 90 ? RedColor : snapshot.MemoryPercent >= 75 ? OrangeColor : GreenColor;
            if (snapshot.GpuMemoryTotalBytes > 0)
            {
                double gpuUsedGb = snapshot.GpuMemoryUsedBytes / (1024.0 * 1024.0 * 1024.0);
                double gpuTotalGb = snapshot.GpuMemoryTotalBytes / (1024.0 * 1024.0 * 1024.0);
                _gpuMemoryValueLabel.Text = gpuUsedGb.ToString("0.0") + " / " + gpuTotalGb.ToString("0.0") + " GB";
                _gpuMemoryValueLabel.ForeColor = snapshot.GpuMemoryPercent >= 90 ? RedColor : snapshot.GpuMemoryPercent >= 75 ? OrangeColor : PurpleColor;
            }
            else
            {
                _gpuMemoryValueLabel.Text = "-- / -- GB";
                _gpuMemoryValueLabel.ForeColor = MutedColor;
            }

            bool running = _controller != null && _controller.IsRunning;
            bool testing = _testSession != null && _testSession.IsActive;
            _targetValueLabel.Text = running ? _controller.TargetDuty.ToString("0.0") + "%" : "--%";
            _modeValueLabel.Text = testing ? "测试运行中" : running ? "温控运行中" : "仅监控";
            _modeValueLabel.ForeColor = testing ? OrangeColor : running ? GreenColor : MutedColor;

            UpdateFanGrid(snapshot);
            UpdateFanSelectionSummary();
            UpdateTestStatusLabel();

            if (_hardware == null || !_hardware.CanControl)
            {
                _statusLabel.Text = "禁止写入";
                _statusLabel.ForeColor = RedColor;
            }
            else if (testing)
            {
                _statusLabel.Text = "测试运行中";
                _statusLabel.ForeColor = OrangeColor;
            }
            else if (running)
            {
                _statusLabel.Text = "温控运行中";
                _statusLabel.ForeColor = GreenColor;
            }
            else
            {
                _statusLabel.Text = "监控中（未写入）";
                _statusLabel.ForeColor = AccentColor;
            }
            _hardwareLabel.Text = snapshot.Motherboard + "  |  " + snapshot.GpuName + "  |  " + snapshot.Chip + "  |  CPU / OPT / AIO / 显卡只读";
            UpdateButtons();
        }

        private void SyncTemperatureSourceCombo(HardwareSnapshot snapshot)
        {
            if (_temperatureSourceCombo == null || snapshot == null)
                return;
            string signature = string.Join("|", snapshot.Temperatures.Select(t => t.Id));
            if (!string.Equals(signature, _temperatureSourceSignature, StringComparison.Ordinal))
            {
                _syncingSourceCombo = true;
                _temperatureSourceCombo.Items.Clear();
                foreach (TemperatureReading reading in snapshot.Temperatures)
                    _temperatureSourceCombo.Items.Add(new ComboItem<string>(reading.DisplayName, reading.Id));
                _temperatureSourceSignature = signature;
                _syncingSourceCombo = false;
            }
            int selectedIndex = -1;
            for (int i = 0; i < _temperatureSourceCombo.Items.Count; i++)
            {
                var item = _temperatureSourceCombo.Items[i] as ComboItem<string>;
                if (item != null && string.Equals(item.Value, _config.TemperatureSource, StringComparison.Ordinal))
                {
                    selectedIndex = i;
                    break;
                }
            }
            if (selectedIndex >= 0 && _temperatureSourceCombo.SelectedIndex != selectedIndex)
            {
                _syncingSourceCombo = true;
                _temperatureSourceCombo.SelectedIndex = selectedIndex;
                _syncingSourceCombo = false;
            }
        }

        private void RebuildFanGrid(HardwareSnapshot snapshot)
        {
            _syncingGrid = true;
            _fanRows.Clear();
            _fanGrid.Rows.Clear();
            foreach (FanReading fan in snapshot.Fans)
            {
                int rowIndex = _fanGrid.Rows.Add();
                DataGridViewRow row = _fanGrid.Rows[rowIndex];
                row.Tag = fan.Id;
                _fanRows[fan.Id] = row;
                DataGridViewCell enabledCell = row.Cells[ColEnabled];
                if (fan.Controllable && fan.Channel.HasValue)
                {
                    enabledCell.Value = _config.EnabledChannels.Contains(fan.Channel.Value);
                    enabledCell.ReadOnly = false;
                    enabledCell.Style.BackColor = CardColor;
                    enabledCell.ToolTipText = "勾选后参与温控与界面测试";
                }
                else
                {
                    enabledCell.Value = null;
                    enabledCell.ReadOnly = true;
                    enabledCell.Style.BackColor = Color.FromArgb(13, 20, 33);
                    enabledCell.ToolTipText = "受保护通道，只读，不写入";
                }
                row.Cells[ColName].Style.ForeColor = fan.Controllable ? TextColor : MutedColor;
            }
            _fanGrid.ClearSelection();
            _syncingGrid = false;
            UpdateFanRows(snapshot);
        }

        private void UpdateFanGrid(HardwareSnapshot snapshot)
        {
            bool rebuild = snapshot.Fans.Count != _fanRows.Count;
            if (!rebuild)
            {
                foreach (FanReading fan in snapshot.Fans)
                {
                    if (!_fanRows.ContainsKey(fan.Id))
                    {
                        rebuild = true;
                        break;
                    }
                }
            }
            if (rebuild)
            {
                RebuildFanGrid(snapshot);
                return;
            }
            UpdateFanRows(snapshot);
        }

        private void UpdateFanRows(HardwareSnapshot snapshot)
        {
            if (_fanGrid == null)
                return;
            _syncingGrid = true;
            bool testing = _testSession != null && _testSession.IsActive;
            int[] testChannels = testing ? _testSession.Channels : new int[0];
            foreach (FanReading fan in snapshot.Fans)
            {
                DataGridViewRow row;
                if (!_fanRows.TryGetValue(fan.Id, out row))
                    continue;
                row.Cells[ColName].Value = fan.Name;
                row.Cells[ColGroup].Value = fan.Group;
                row.Cells[ColRpm].Value = fan.Available ? Math.Round(fan.Rpm).ToString(CultureInfo.InvariantCulture) + " RPM" : "-- RPM";
                row.Cells[ColDuty].Value = fan.Duty.HasValue ? fan.Duty.Value.ToString("0.0") + "%" : "--";
                row.Cells[ColMode].Value = FanModeText(fan);
                row.Cells[ColMode].Style.ForeColor = fan.Mode == ControlMode.Software && fan.Controllable ? AccentColor : MutedColor;
                row.Cells[ColState].Value = FanStateText(fan, testChannels);
                row.Cells[ColState].Style.ForeColor = FanStateColor(fan, testChannels);
                row.Cells[ColRpm].Style.ForeColor = fan.Available && fan.Rpm > 0 ? TextColor : MutedColor;
                row.Cells[ColGroup].Style.ForeColor = fan.Controllable ? AccentColor : MutedColor;
            }
            _syncingGrid = false;
        }

        private string FanModeText(FanReading fan)
        {
            if (fan.Group == "显卡")
                return "显卡只读";
            if (fan.Mode == ControlMode.Software)
                return "软件控制";
            return "BIOS 自动";
        }

        private string FanStateText(FanReading fan)
        {
            bool testing = _testSession != null && _testSession.IsActive;
            return FanStateText(fan, testing ? _testSession.Channels : new int[0]);
        }

        private string FanStateText(FanReading fan, int[] testChannels)
        {
            if (!fan.Available)
                return "传感器不可用";
            if (!fan.Controllable)
                return fan.Group == "显卡" ? "显卡只读" : "受保护 · 只读";
            if (testChannels != null && fan.Channel.HasValue && testChannels.Contains(fan.Channel.Value))
                return "测试中";
            if (fan.Rpm > 0)
                return "运行中";
            return "未检测到转动";
        }

        private Color FanStateColor(FanReading fan, int[] testChannels)
        {
            if (!fan.Available)
                return RedColor;
            if (!fan.Controllable)
                return MutedColor;
            if (testChannels != null && fan.Channel.HasValue && testChannels.Contains(fan.Channel.Value))
                return OrangeColor;
            return fan.Rpm > 0 ? GreenColor : OrangeColor;
        }

        private void UpdateFanSelectionSummary()
        {
            if (_fanCardSubtitleLabel == null || _config == null)
                return;
            int fanCount = _lastSnapshot != null ? _lastSnapshot.Fans.Count : 0;
            string selected = _config.EnabledChannels.Count == 0
                ? "未选择"
                : string.Join("、", _config.EnabledChannels.Select(ChannelName));
            _fanCardSubtitleLabel.Text = "已识别 " + fanCount + " 路风扇 · 已选：" + selected + " · 仅机箱风扇可写入";
        }

        private void SyncGridSelectionFromConfig()
        {
            if (_fanGrid == null || _lastSnapshot == null)
                return;
            _syncingGrid = true;
            foreach (FanReading fan in _lastSnapshot.Fans)
            {
                DataGridViewRow row;
                if (!_fanRows.TryGetValue(fan.Id, out row))
                    continue;
                DataGridViewCell cell = row.Cells[ColEnabled];
                if (fan.Controllable && fan.Channel.HasValue)
                    cell.Value = _config.EnabledChannels.Contains(fan.Channel.Value);
            }
            _syncingGrid = false;
        }

        private string ChannelName(int channel)
        {
            string name;
            return _channelNames.TryGetValue(channel, out name) ? name : "通道 " + channel;
        }

        private static double AverageDuty(HardwareSnapshot snapshot)
        {
            double sum = 0;
            int count = 0;
            foreach (FanReading fan in snapshot.Fans)
            {
                if (fan.Controllable && fan.Duty.HasValue)
                {
                    sum += fan.Duty.Value;
                    count++;
                }
            }
            return count > 0 ? sum / count : 0;
        }

        private void IdentifyButton_Click(object sender, EventArgs e)
        {
            try
            {
                IdentifyFansCore();
            }
            catch (Exception ex)
            {
                Log("识别风扇失败：" + ex.Message);
                MessageBox.Show(this, ex.Message, "识别风扇失败", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void StartButton_Click(object sender, EventArgs e)
        {
            try
            {
                StartControllerCore();
            }
            catch (Exception ex)
            {
                Log("启动温控失败：" + ex.Message);
                try
                {
                    if (_controller != null)
                        _controller.Stop();
                }
                catch
                {
                }
                UpdateButtons();
                MessageBox.Show(this, ex.Message, "启动温控失败", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void StopButton_Click(object sender, EventArgs e)
        {
            try
            {
                StopControllerCore();
                StopTestCore();
            }
            catch (Exception ex)
            {
                Log("停止或恢复失败：" + ex.Message);
                MessageBox.Show(this, ex.Message, "停止失败", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            UpdateButtons();
        }

        private void RestoreButton_Click(object sender, EventArgs e)
        {
            try
            {
                RestoreBiosCore();
            }
            catch (Exception ex)
            {
                Log("恢复 BIOS 失败：" + ex.Message);
                MessageBox.Show(this, ex.Message, "恢复 BIOS 失败", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            UpdateButtons();
        }

        private void TestStartButton_Click(object sender, EventArgs e)
        {
            try
            {
                StartTestCore(null, (double)_testDutyNumeric.Value, (int)_testDurationNumeric.Value, "界面");
            }
            catch (Exception ex)
            {
                Log("开始风扇测试失败：" + ex.Message);
                MessageBox.Show(this, ex.Message, "开始测试失败", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            UpdateButtons();
        }

        private void TestStopButton_Click(object sender, EventArgs e)
        {
            try
            {
                StopTestCore();
            }
            catch (Exception ex)
            {
                Log("停止风扇测试失败：" + ex.Message);
                MessageBox.Show(this, ex.Message, "停止测试失败", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            UpdateButtons();
        }

        private void FanGrid_CellValueChanged(object sender, DataGridViewCellEventArgs e)
        {
            if (_syncingGrid || _loadingUi || _config == null || e.RowIndex < 0 || e.ColumnIndex != ColEnabled)
                return;
            DataGridViewRow row = _fanGrid.Rows[e.RowIndex];
            string id = row.Tag as string;
            FanReading fan = _lastSnapshot != null ? _lastSnapshot.Fans.FirstOrDefault(f => f.Id == id) : null;
            if (fan == null || !fan.Controllable || !fan.Channel.HasValue)
            {
                SyncGridSelectionFromConfig();
                return;
            }
            if (_controller != null && _controller.IsRunning || _testSession != null && _testSession.IsActive)
            {
                SyncGridSelectionFromConfig();
                return;
            }
            bool enabled = row.Cells[ColEnabled].Value is bool && (bool)row.Cells[ColEnabled].Value;
            List<int> channels = new List<int>(_config.EnabledChannels);
            if (enabled && !channels.Contains(fan.Channel.Value))
                channels.Add(fan.Channel.Value);
            if (!enabled)
                channels.Remove(fan.Channel.Value);
            if (channels.Count == 0)
            {
                Log("至少保留一路机箱风扇参与温控/测试。");
                SyncGridSelectionFromConfig();
                return;
            }
            try
            {
                channels.Sort();
                _config.EnabledChannels = channels;
                _config.Save(_configPath);
                if (_controller != null)
                    _controller.ResetTracking();
                UpdateFanSelectionSummary();
                Log("参与温控/测试的机箱风扇：" + string.Join("、", channels.Select(ChannelName)));
            }
            catch (Exception ex)
            {
                Log("保存风扇选择失败：" + ex.Message);
                SyncGridSelectionFromConfig();
            }
            UpdateButtons();
        }

        private void ApplyCurvePreset(string curveText, string label)
        {
            try
            {
                ApplyCurveCore(curveText, label);
            }
            catch (Exception ex)
            {
                Log("应用曲线预设失败：" + ex.Message);
            }
        }

        private void ApplyCurveButton_Click(object sender, EventArgs e)
        {
            try
            {
                ApplyCurveCore(_curveTextBox.Text, "手动");
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "曲线无效", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                _curveTextBox.Text = CurveMath.Format(_config.Curve);
            }
        }

        private void ResetCurveButton_Click(object sender, EventArgs e)
        {
            ApplyCurvePreset(string.Join(" ", BalancedCurve), "均衡预设");
        }

        private void SettingNumeric_ValueChanged(object sender, EventArgs e)
        {
            if (_loadingUi || _config == null || _hysteresisNumeric == null || _intervalNumeric == null || _failsafeNumeric == null)
                return;
            _config.Hysteresis = (double)_hysteresisNumeric.Value;
            _config.IntervalSeconds = (int)_intervalNumeric.Value;
            _config.FailsafeDuty = (double)_failsafeNumeric.Value;
            _timer.Interval = _config.IntervalSeconds * 1000;
            if (_controller != null)
                _controller.ResetTracking();
            try
            {
                _config.Save(_configPath);
            }
            catch (Exception ex)
            {
                Log("保存设置失败：" + ex.Message);
            }
        }

        private void FixedDutyNumeric_ValueChanged(object sender, EventArgs e)
        {
            if (_loadingUi || _config == null || _fixedDutyNumeric == null)
                return;
            _config.FixedDuty = (double)_fixedDutyNumeric.Value;
            if (_controller != null)
                _controller.ResetTracking();
            try
            {
                _config.Save(_configPath);
            }
            catch (Exception ex)
            {
                Log("保存固定占空比失败：" + ex.Message);
            }
        }

        private void TemperatureSourceCombo_SelectedIndexChanged(object sender, EventArgs e)
        {
            if (_loadingUi || _syncingSourceCombo || _config == null)
                return;
            var item = _temperatureSourceCombo.SelectedItem as ComboItem<string>;
            if (item == null || string.Equals(item.Value, _config.TemperatureSource, StringComparison.Ordinal))
                return;
            _config.TemperatureSource = item.Value;
            try
            {
                _config.Save(_configPath);
                if (_controller != null)
                    _controller.ResetTracking();
                Log("温度源已切换为：" + item.Text);
            }
            catch (Exception ex)
            {
                Log("保存温度源失败：" + ex.Message);
            }
        }

        private void StrategyCombo_SelectedIndexChanged(object sender, EventArgs e)
        {
            if (_loadingUi || _config == null)
                return;
            var item = _strategyCombo.SelectedItem as ComboItem<ControlStrategy>;
            if (item == null || item.Value == _config.Strategy)
                return;
            if (item.Value == ControlStrategy.FixedDuty)
            {
                var args = new Dictionary<string, object> { { "duty", (double)_fixedDutyNumeric.Value } };
                SetControlModeCore("fixed", args, true);
            }
            else
            {
                SetControlModeCore("curve", null, true);
            }
        }

        private void AutoStartCheck_CheckedChanged(object sender, EventArgs e)
        {
            if (_loadingUi || _config == null)
                return;
            bool enabled = _autoStartCheck.Checked;
            try
            {
                StartupManager.SetEnabled(enabled, Application.ExecutablePath);
                _config.AutoStart = enabled;
                _config.Save(_configPath);
                Log(enabled ? "已启用当前用户开机自启。" : "已取消当前用户开机自启。");
            }
            catch (Exception ex)
            {
                _autoStartCheck.Checked = !enabled;
                Log("设置开机自启失败：" + ex.Message);
                MessageBox.Show(this, ex.Message, "开机自启设置失败", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void AutoControlCheck_CheckedChanged(object sender, EventArgs e)
        {
            if (_loadingUi || _config == null)
                return;
            _config.AutoControl = _autoControlCheck.Checked;
            try
            {
                _config.Save(_configPath);
                Log(_config.AutoControl ? "已设置为开机自启后自动温控。" : "已取消开机自启后自动温控。");
            }
            catch (Exception ex)
            {
                Log("保存自动温控设置失败：" + ex.Message);
            }
        }

        private void McpCheck_CheckedChanged(object sender, EventArgs e)
        {
            if (_loadingUi || _config == null)
                return;
            bool enabled = _mcpCheck.Checked;
            _config.McpEnabled = enabled;
            try
            {
                _config.Save(_configPath);
            }
            catch (Exception ex)
            {
                Log("保存 MCP 设置失败：" + ex.Message);
            }
            if (enabled)
            {
                StartMcpServerCore();
            }
            else
            {
                StopMcpServerCore();
                UpdateMcpStatus("MCP 服务已关闭", MutedColor);
                Log("MCP 服务已关闭。");
            }
        }

        private void McpPortNumeric_ValueChanged(object sender, EventArgs e)
        {
            if (_loadingUi || _config == null || _mcpPortNumeric == null)
                return;
            int port = (int)_mcpPortNumeric.Value;
            if (port == _config.McpPort)
                return;
            _config.McpPort = port;
            try
            {
                _config.Save(_configPath);
            }
            catch (Exception ex)
            {
                Log("保存 MCP 端口失败：" + ex.Message);
                return;
            }
            if (_config.McpEnabled)
            {
                StopMcpServerCore();
                StartMcpServerCore();
                Log("MCP 端口已切换为 " + port + "。");
            }
        }

        private void UpdateButtons()
        {
            if (_startButton == null)
                return;
            bool ready = _hardware != null && _hardware.CanControl;
            bool running = _controller != null && _controller.IsRunning;
            bool testing = _testSession != null && _testSession.IsActive;
            bool idle = !running && !testing;
            bool hasSelection = _config != null && _config.EnabledChannels != null && _config.EnabledChannels.Count > 0;
            bool identifyEnabled = _hardware != null && idle;
            bool startEnabled = ready && idle && hasSelection && !string.IsNullOrEmpty(_config.TemperatureSource);
            bool stopEnabled = ready && (running || testing);
            bool testStartEnabled = ready && idle && hasSelection;
            bool testStopEnabled = ready && testing;
            ApplyButtonState(_identifyButton, identifyEnabled, AccentColor);
            ApplyButtonState(_startButton, startEnabled, AccentColor);
            ApplyButtonState(_stopButton, stopEnabled, OrangeColor);
            ApplyButtonState(_restoreButton, ready, MutedColor);
            ApplyButtonState(_testStartButton, testStartEnabled, AccentColor);
            ApplyButtonState(_testStopButton, testStopEnabled, OrangeColor);
            if (_fanGrid != null && _fanGrid.Columns.Count > 0)
                _fanGrid.Columns[ColEnabled].ReadOnly = !(ready && idle);
        }

        private static void ApplyButtonState(Button button, bool enabled, Color enabledColor)
        {
            if (button == null)
                return;
            button.Enabled = enabled;
            button.BackColor = enabled ? enabledColor : Color.FromArgb(26, 36, 53);
            button.ForeColor = enabled ? Color.FromArgb(8, 15, 25) : Color.FromArgb(100, 116, 139);
        }

        private void ShowFromTray()
        {
            Show();
            WindowState = FormWindowState.Normal;
            Activate();
        }

        private void HideToTray(bool notify = true)
        {
            Hide();
            if (notify)
                _trayIcon.ShowBalloonTip(1500, "本机风扇控制", "程序仍在后台监控。双击托盘图标可打开界面。", ToolTipIcon.Info);
        }

        private void Log(string message)
        {
            string line = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + message + Environment.NewLine;
            try
            {
                lock (_logLock)
                    File.AppendAllText(_logPath, line, System.Text.Encoding.UTF8);
            }
            catch
            {
            }
            if (_logTextBox == null)
                return;
            if (_logTextBox.InvokeRequired)
            {
                _logTextBox.BeginInvoke(new Action<string>(AppendLog), line);
                return;
            }
            AppendLog(line);
        }

        private void AppendLog(string line)
        {
            _logTextBox.AppendText(line);
            if (_logTextBox.TextLength > 16000)
                _logTextBox.Text = _logTextBox.Text.Substring(_logTextBox.TextLength - 12000);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (_closingHandled)
            {
                base.OnFormClosing(e);
                return;
            }
            try
            {
                if (_testSession != null && _testSession.IsActive)
                    _testSession.Stop();
                if (_controller != null)
                    _controller.Stop();
                if (_hardware != null && _hardware.CanControl)
                    _hardware.RestoreChassisDefaults();
                _timer.Stop();
                _testTimer.Stop();
                StopMcpServerCore();
                _trayIcon.Visible = false;
                if (_hardware != null)
                    _hardware.Dispose();
                _closingHandled = true;
            }
            catch (Exception ex)
            {
                e.Cancel = true;
                Log("退出恢复失败，已保持程序运行：" + ex.Message);
                MessageBox.Show(this, "退出时恢复 BIOS 失败，程序将保持运行。\n\n" + ex.Message, "恢复失败", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            base.OnFormClosing(e);
        }
    }
}
