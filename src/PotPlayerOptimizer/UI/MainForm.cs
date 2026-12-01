using System.Diagnostics;
using PotPlayerOptimizer.Core;
using PotPlayerOptimizer.Core.FileAssoc;

namespace PotPlayerOptimizer.UI;

public sealed class MainForm : Form
{
    private readonly AppSettings _settings;

    private CheckBox _chkEnabled = null!;
    private NumericUpDown _numDelay = null!;
    private CheckBox _chkOverlay = null!;
    private ComboBox _cboSpeedMode = null!;
    private NumericUpDown _numSpeedStep = null!;
    private Label _lblPluginStatus = null!;
    private Button _btnInstall = null!;
    private Button _btnUninstall = null!;

    private DataGridView _grid = null!;
    private readonly List<KeyBinding> _bindings = new();

    private TextBox _txtPath = null!;
    private CheckBox _chkAssoc = null!;
    private CheckedListBox _clbExt = null!;
    private TextBox _txtStatus = null!;
    private Label _lblSaveInfo = null!;

    private TextBox _txtLog = null!;
    private readonly ToolTip _tip = new();

    public MainForm(AppSettings settings)
    {
        _settings = settings;

        Text = "PotPlayer 优化配置器";
        ClientSize = new Size(800, 706);
        StartPosition = FormStartPosition.CenterScreen;
        Font = new Font("Microsoft YaHei UI", 9F);
        BackColor = Color.FromArgb(246, 247, 250);
        Icon = AppIconFactory.CreateAppIcon();
        MinimumSize = new Size(760, 680);

        BuildHeader();
        BuildTabs();
        BuildFooter();

        LoadFromSettings(_settings);
        RefreshPluginStatus();

        Logger.LineAdded += OnLogLine;
    }

    private void BuildHeader()
    {
        var title = new Label
        {
            Text = "PotPlayer 优化配置器",
            Font = new Font("Microsoft YaHei UI", 15F, FontStyle.Bold),
            ForeColor = Color.FromArgb(28, 32, 42),
            Location = new Point(16, 10),
            AutoSize = true
        };

        var subtitle = new Label
        {
            Text = "长按 ← / → 倒放与倍速（进程内插件）  ·  修复 Windows 11 默认打开方式",
            ForeColor = Color.FromArgb(110, 116, 130),
            Location = new Point(18, 38),
            AutoSize = true
        };

        Controls.Add(title);
        Controls.Add(subtitle);
    }

    private void BuildFooter()
    {
        var btnSave = new Button
        {
            Text = "保存并应用",
            Location = new Point(508, 656),
            Size = new Size(156, 38),
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(255, 138, 0),
            ForeColor = Color.White,
            Font = new Font("Microsoft YaHei UI", 10F, FontStyle.Bold)
        };
        btnSave.FlatAppearance.BorderSize = 0;
        btnSave.Click += (_, _) => SaveAll(fromButton: true);

        var btnClose = new Button
        {
            Text = "关闭",
            Location = new Point(672, 656),
            Size = new Size(112, 38),
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.White
        };
        btnClose.Click += (_, _) => Close();

        _lblSaveInfo = new Label
        {
            Location = new Point(16, 664),
            Size = new Size(480, 24),
            ForeColor = Color.FromArgb(90, 150, 90)
        };

        Controls.Add(btnSave);
        Controls.Add(btnClose);
        Controls.Add(_lblSaveInfo);
    }

    private void BuildTabs()
    {
        var tabs = new TabControl
        {
            Location = new Point(12, 66),
            Size = new Size(776, 580)
        };

        var page1 = new TabPage("长按插件") { BackColor = Color.FromArgb(250, 251, 253) };
        var page2 = new TabPage("文件关联") { BackColor = Color.FromArgb(250, 251, 253) };
        var page3 = new TabPage("日志 / 关于") { BackColor = Color.FromArgb(250, 251, 253) };

        BuildPage1(page1);
        BuildPage2(page2);
        BuildPage3(page3);

        tabs.TabPages.Add(page1);
        tabs.TabPages.Add(page2);
        tabs.TabPages.Add(page3);
        Controls.Add(tabs);
    }

    // ------------------------------------------------------------------
    //  长按插件
    // ------------------------------------------------------------------
    private void BuildPage1(TabPage page)
    {
        var g0 = new GroupBox { Text = "插件", Location = new Point(10, 8), Size = new Size(736, 92) };

        _lblPluginStatus = new Label
        {
            Location = new Point(16, 24),
            Size = new Size(700, 22),
            Text = "检测中…",
            AutoEllipsis = true
        };

        _btnInstall = new Button
        {
            Text = "安装 / 更新插件",
            Location = new Point(16, 50),
            Size = new Size(140, 32),
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(255, 138, 0),
            ForeColor = Color.White
        };
        _btnInstall.FlatAppearance.BorderSize = 0;
        _btnInstall.Click += (_, _) => InstallPlugin();

        _btnUninstall = new Button
        {
            Text = "卸载插件",
            Location = new Point(166, 50),
            Size = new Size(96, 32),
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.White
        };
        _btnUninstall.Click += (_, _) => UninstallPlugin();

        var hint = new Label
        {
            Text = "安装到 PotPlayer 后需重启播放器；之后修改设置会即时生效。",
            Location = new Point(276, 56),
            Size = new Size(440, 20),
            ForeColor = Color.FromArgb(130, 136, 150)
        };

        g0.Controls.AddRange(new Control[] { _lblPluginStatus, _btnInstall, _btnUninstall, hint });

        var g1 = new GroupBox { Text = "开关", Location = new Point(10, 106), Size = new Size(736, 54) };
        _chkEnabled = new CheckBox
        {
            Text = "启用长按控制（仅在 PotPlayer 窗口处于前台时拦截按键）",
            Location = new Point(16, 21),
            Size = new Size(540, 22)
        };
        g1.Controls.Add(_chkEnabled);

        var g2 = new GroupBox { Text = "参数", Location = new Point(10, 166), Size = new Size(736, 96) };

        var lblDelay = new Label { Text = "长按判定", Location = new Point(16, 28), AutoSize = true };
        _numDelay = new NumericUpDown
        {
            Location = new Point(84, 24),
            Width = 70,
            Minimum = 80,
            Maximum = 2000,
            Increment = 10
        };
        var lblMs = new Label { Text = "毫秒（按住超过该时间才触发）", Location = new Point(160, 28), AutoSize = true };

        _chkOverlay = new CheckBox { Text = "显示屏幕提示", Location = new Point(16, 62), Size = new Size(150, 22) };

        var lblMode = new Label { Text = "倍速方式", Location = new Point(438, 28), AutoSize = true };
        _cboSpeedMode = new ComboBox
        {
            Location = new Point(506, 24),
            Width = 210,
            DropDownStyle = ComboBoxStyle.DropDownList
        };
        _cboSpeedMode.Items.AddRange(new object[]
        {
            "自动（推荐）",
            "精确（需新版 PotPlayer）",
            "绝对（回到 1× 再调速）",
            "增量（保留当前速度）"
        });

        var lblStep = new Label { Text = "调速步长", Location = new Point(438, 62), AutoSize = true };
        _numSpeedStep = new NumericUpDown
        {
            Location = new Point(506, 58),
            Width = 74,
            Minimum = 0.05m,
            Maximum = 1.0m,
            DecimalPlaces = 2,
            Increment = 0.05m
        };
        var lblStepHint = new Label
        {
            Text = "需与播放器一致",
            Location = new Point(588, 62),
            AutoSize = true,
            ForeColor = Color.FromArgb(130, 136, 150)
        };

        var tip = new ToolTip();
        tip.SetToolTip(_numSpeedStep, "必须与 PotPlayer 设置里的「速度调整单位」一致（默认 0.1），否则长按倍速的数值会偏大或偏小。");

        g2.Controls.AddRange(new Control[]
        {
            lblDelay, _numDelay, lblMs, _chkOverlay,
            lblMode, _cboSpeedMode, lblStep, _numSpeedStep, lblStepHint
        });

        var g3 = new GroupBox { Text = "按键绑定", Location = new Point(10, 268), Size = new Size(736, 274) };
        _grid = new DataGridView
        {
            Location = new Point(16, 26),
            Size = new Size(704, 180),
            AllowUserToAddRows = false,
            AllowUserToDeleteRows = false,
            AllowUserToResizeRows = false,
            ReadOnly = true,
            RowHeadersVisible = false,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect,
            MultiSelect = false,
            BackgroundColor = Color.White,
            BorderStyle = BorderStyle.FixedSingle,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
            EnableHeadersVisualStyles = false
        };
        _grid.ColumnHeadersDefaultCellStyle.BackColor = Color.FromArgb(240, 242, 246);
        _grid.ColumnHeadersDefaultCellStyle.ForeColor = Color.FromArgb(60, 66, 80);
        _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "按键", FillWeight = 30 });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "长按动作", FillWeight = 42 });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "参数", FillWeight = 28 });
        _grid.CellDoubleClick += (_, e) => { if (e.RowIndex >= 0) EditBinding(e.RowIndex); };

        var btnAdd = MakeSmallButton("添加", 16, 214);
        btnAdd.Click += (_, _) => AddBinding();
        var btnEdit = MakeSmallButton("编辑", 106, 214);
        btnEdit.Click += (_, _) => EditBinding(SelectedIndex());
        var btnDel = MakeSmallButton("删除", 196, 214);
        btnDel.Click += (_, _) => RemoveBinding(SelectedIndex());
        var btnReset = MakeSmallButton("恢复默认", 286, 214, 110);
        btnReset.Click += (_, _) =>
        {
            _bindings.Clear();
            foreach (var b in AppSettings.CreateDefaultBindings()) _bindings.Add(b);
            RefreshGrid();
        };

        var hint2 = new Label
        {
            Text = "短按仍然执行 PotPlayer 原有功能（← 后退、→ 前进）。长按才会触发上面的动作。",
            Location = new Point(16, 250),
            Size = new Size(704, 20),
            ForeColor = Color.FromArgb(130, 136, 150)
        };

        g3.Controls.AddRange(new Control[] { _grid, btnAdd, btnEdit, btnDel, btnReset, hint2 });

        page.Controls.AddRange(new Control[] { g0, g1, g2, g3 });
    }

    private Button MakeSmallButton(string text, int x, int y, int width = 84) => new()
    {
        Text = text,
        Location = new Point(x, y),
        Size = new Size(width, 30),
        FlatStyle = FlatStyle.Flat,
        BackColor = Color.White
    };

    private int SelectedIndex() => _grid.SelectedRows.Count > 0 ? _grid.SelectedRows[0].Index : -1;

    private void AddBinding()
    {
        using var dlg = new BindingEditForm(null);
        if (dlg.ShowDialog(this) != DialogResult.OK) return;

        if (_bindings.Any(b => b.SameKey(dlg.Binding)))
        {
            MessageBox.Show(this, "这个按键已经绑定了，请先删除旧绑定。", "重复的按键",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        _bindings.Add(dlg.Binding);
        RefreshGrid();
    }

    private void EditBinding(int index)
    {
        if (index < 0 || index >= _bindings.Count) return;

        using var dlg = new BindingEditForm(_bindings[index]);
        if (dlg.ShowDialog(this) != DialogResult.OK) return;

        if (_bindings.Where((b, i) => i != index).Any(b => b.SameKey(dlg.Binding)))
        {
            MessageBox.Show(this, "这个按键已经绑定了，请换一个。", "重复的按键",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        _bindings[index] = dlg.Binding;
        RefreshGrid();
    }

    private void RemoveBinding(int index)
    {
        if (index < 0 || index >= _bindings.Count) return;
        _bindings.RemoveAt(index);
        RefreshGrid();
    }

    private void RefreshGrid()
    {
        _grid.Rows.Clear();
        foreach (var b in _bindings)
            _grid.Rows.Add(b.KeyText, b.ActionText.Split(' ')[0] switch
            {
                "倍速" => "倍速播放",
                "连续快退" => "连续快退",
                "逐帧倒放" => "逐帧倒放",
                _ => b.ActionText
            }, b.Action == HoldAction.Speed ? $"{b.Speed:0.0}×"
                : b.Action == HoldAction.Reverse ? $"{b.Fps} fps" : "—");

        if (_grid.Rows.Count > 0 && _grid.SelectedRows.Count == 0)
            _grid.Rows[0].Selected = true;
    }

    // ------------------------------------------------------------------
    //  插件安装
    // ------------------------------------------------------------------
    private void RefreshPluginStatus()
    {
        string exe = _txtPath?.Text.Trim() ?? _settings.PotPlayerPath;
        if (!File.Exists(exe))
        {
            _lblPluginStatus.Text = "插件状态：未找到 PotPlayer 路径，请到“文件关联”页选择。";
            _lblPluginStatus.ForeColor = Color.FromArgb(190, 100, 40);
            _btnInstall.Enabled = false;
            _btnUninstall.Enabled = false;
            return;
        }

        bool installed = PluginInstaller.IsInstalled(exe);
        bool running = IsPotPlayerRunning();

        string state = installed ? "已安装" : "未安装";
        string run = running ? "PotPlayer 正在运行" : "PotPlayer 未运行";
        _lblPluginStatus.Text = $"插件状态：{state}　·　{run}　·　{PluginInstaller.StatisticsDir(exe)}";
        _lblPluginStatus.ForeColor = installed ? Color.FromArgb(60, 150, 80) : Color.FromArgb(120, 126, 140);

        _tip.SetToolTip(_lblPluginStatus, PluginInstaller.StatisticsDir(exe));

        _btnInstall.Text = installed ? "重新安装 / 更新" : "安装插件";
        _btnInstall.Enabled = true;
        _btnUninstall.Enabled = installed;
    }

    private void InstallPlugin()
    {
        string exe = _txtPath.Text.Trim();
        if (!File.Exists(exe))
        {
            MessageBox.Show(this, "请先选择有效的 PotPlayerMini64.exe。", "路径无效",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        var s = CollectSettings();
        SettingsStore.Save(s);
        PluginConfig.Save(s);

        try
        {
            PluginInstaller.Install(exe);
        }
        catch (Exception ex)
        {
            Logger.Error("安装插件失败", ex);
            MessageBox.Show(this,
                "安装失败：" + ex.Message +
                (IsPotPlayerRunning() ? "\n\n请先关闭 PotPlayer 再安装（DLL 正被占用）。" : ""),
                "安装失败", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }

        Logger.Info("插件已安装到 " + PluginInstaller.StatisticsDir(exe));
        RefreshPluginStatus();

        MessageBox.Show(this,
            "插件已安装到：\n" + PluginInstaller.StatisticsDir(exe) +
            "\n\n如果 PotPlayer 正在运行，请重启它后生效。\n之后在左侧修改设置并保存即可即时生效。",
            "安装完成", MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    private void UninstallPlugin()
    {
        string exe = _txtPath.Text.Trim();
        if (!File.Exists(exe)) return;

        if (MessageBox.Show(this, "确定要移除 PotPlayer 中的长按插件吗？", "卸载插件",
                MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
            return;

        try
        {
            PluginInstaller.Uninstall(exe);
        }
        catch (Exception ex)
        {
            Logger.Error("卸载插件失败", ex);
            MessageBox.Show(this, "卸载失败：" + ex.Message +
                (IsPotPlayerRunning() ? "\n\n请先关闭 PotPlayer。" : ""),
                "卸载失败", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }

        Logger.Info("插件已从 PotPlayer 移除");
        RefreshPluginStatus();
        MessageBox.Show(this, "插件已移除。配置文件仍保留，重新安装后会继续使用。", "已卸载",
            MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    private static bool IsPotPlayerRunning() =>
        Process.GetProcesses().Any(p =>
        {
            try
            {
                return p.ProcessName.StartsWith("PotPlayer", StringComparison.OrdinalIgnoreCase);
            }
            catch { return false; }
            finally { p.Dispose(); }
        });

    // ------------------------------------------------------------------
    //  文件关联
    // ------------------------------------------------------------------
    private void BuildPage2(TabPage page)
    {
        var g1 = new GroupBox { Text = "PotPlayer 程序", Location = new Point(10, 8), Size = new Size(736, 76) };

        _txtPath = new TextBox { Location = new Point(16, 28), Width = 556 };
        _txtPath.TextChanged += (_, _) => RefreshPluginStatus();

        var btnBrowse = new Button
        {
            Text = "浏览…",
            Location = new Point(578, 26),
            Size = new Size(64, 28),
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.White
        };
        btnBrowse.Click += (_, _) =>
        {
            using var dlg = new OpenFileDialog
            {
                Filter = "PotPlayer|PotPlayer*.exe|可执行文件|*.exe",
                Title = "选择 PotPlayerMini64.exe"
            };
            if (dlg.ShowDialog(this) == DialogResult.OK) _txtPath.Text = dlg.FileName;
        };

        var btnDetect = new Button
        {
            Text = "自动检测",
            Location = new Point(648, 26),
            Size = new Size(74, 28),
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.White
        };
        btnDetect.Click += (_, _) =>
        {
            string? path = PotPlayerController.FindPotPlayerPath();
            if (path == null)
                MessageBox.Show(this, "没有找到 PotPlayer，请手动选择 PotPlayerMini64.exe。", "未找到",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
            else
                _txtPath.Text = path;
        };

        g1.Controls.AddRange(new Control[] { _txtPath, btnBrowse, btnDetect });

        var g2 = new GroupBox { Text = "默认打开方式", Location = new Point(10, 90), Size = new Size(736, 116) };

        _chkAssoc = new CheckBox
        {
            Text = "把下面的文件格式绑定为 PotPlayer 默认打开",
            Location = new Point(16, 24),
            Size = new Size(360, 22)
        };

        var btnApplyAssoc = new Button
        {
            Text = "立即绑定",
            Location = new Point(408, 20),
            Size = new Size(96, 32),
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(255, 138, 0),
            ForeColor = Color.White
        };
        btnApplyAssoc.FlatAppearance.BorderSize = 0;
        btnApplyAssoc.Click += (_, _) => ApplyAssociationNow();

        var btnCheck = new Button
        {
            Text = "检查状态",
            Location = new Point(510, 20),
            Size = new Size(96, 32),
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.White
        };
        btnCheck.Click += (_, _) => CheckAssociationStatus(showMessage: true);

        var btnSys = new Button
        {
            Text = "系统默认应用",
            Location = new Point(612, 20),
            Size = new Size(108, 32),
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.White
        };
        btnSys.Click += (_, _) => FileAssociationService.OpenDefaultAppsSettings();

        var lblAssocHint = new Label
        {
            Text = "Win10/11 的 UserChoice 带哈希校验，系统“设置”里改默认应用经常失效；" +
                   "本工具写入合规 Hash，可直接生效。不会常驻后台，需要时可再次点击“立即绑定”。",
            Location = new Point(16, 60),
            Size = new Size(700, 44),
            ForeColor = Color.FromArgb(130, 136, 150)
        };

        g2.Controls.AddRange(new Control[]
        {
            _chkAssoc, btnApplyAssoc, btnCheck, btnSys, lblAssocHint
        });

        var g3 = new GroupBox { Text = "文件类型", Location = new Point(10, 212), Size = new Size(736, 342) };

        _clbExt = new CheckedListBox
        {
            Location = new Point(16, 26),
            Size = new Size(382, 288),
            CheckOnClick = true,
            MultiColumn = true,
            ColumnWidth = 182,
            IntegralHeight = false,
            BorderStyle = BorderStyle.FixedSingle
        };
        foreach (string ext in FileAssociationService.AllExtensions)
            _clbExt.Items.Add(new ExtItem(ext));

        int bx = 408, by = 26;
        var btnAll = MakeSmallButton("全选", bx, by, 90);
        btnAll.Click += (_, _) => SetAllChecks(_ => true);
        var btnRecommended = MakeSmallButton("推荐（视频）", bx, by + 36, 90);
        btnRecommended.Click += (_, _) => SetAllChecks(e => FileAssociationService.IsVideo(e) ||
                                                          FileAssociationService.IsPlaylist(e));
        var btnVideo = MakeSmallButton("仅视频", bx, by + 72, 90);
        btnVideo.Click += (_, _) => SetAllChecks(FileAssociationService.IsVideo);
        var btnAudio = MakeSmallButton("仅音频", bx, by + 108, 90);
        btnAudio.Click += (_, _) => SetAllChecks(FileAssociationService.IsAudio);
        var btnNone = MakeSmallButton("清空", bx, by + 144, 90);
        btnNone.Click += (_, _) => SetAllChecks(_ => false);

        _txtStatus = new TextBox
        {
            Location = new Point(508, 26),
            Size = new Size(212, 288),
            Multiline = true,
            ReadOnly = true,
            ScrollBars = ScrollBars.Vertical,
            BackColor = Color.White,
            BorderStyle = BorderStyle.FixedSingle,
            Font = new Font("Consolas", 8.5F)
        };

        var hint2 = new Label
        {
            Text = "建议只勾选视频和播放列表，避免接管音频/字幕。",
            Location = new Point(16, 318),
            Size = new Size(600, 18),
            ForeColor = Color.FromArgb(130, 136, 150)
        };

        g3.Controls.AddRange(new Control[]
        {
            _clbExt, btnAll, btnRecommended, btnVideo, btnAudio, btnNone, _txtStatus, hint2
        });

        page.Controls.AddRange(new Control[] { g1, g2, g3 });
    }

    private sealed class ExtItem
    {
        public string Ext { get; }
        public ExtItem(string ext) => Ext = ext;
        public override string ToString() => $"{Ext}  {FileAssociationService.FriendlyName(Ext)}";
    }

    private void SetAllChecks(Func<string, bool> predicate)
    {
        for (int i = 0; i < _clbExt.Items.Count; i++)
        {
            var item = (ExtItem)_clbExt.Items[i];
            _clbExt.SetItemChecked(i, predicate(item.Ext));
        }
    }

    private List<string> SelectedExtensions() =>
        _clbExt.CheckedItems.Cast<ExtItem>().Select(i => i.Ext).ToList();

    private void ApplyAssociationNow()
    {
        SaveAll(fromButton: false, applyAssociations: true);
        CheckAssociationStatus(showMessage: false);
    }

    private void CheckAssociationStatus(bool showMessage)
    {
        string exe = _txtPath.Text.Trim();
        if (!File.Exists(exe))
        {
            _txtStatus.Text = "PotPlayer 路径无效";
            return;
        }

        var service = new FileAssociationService(exe);
        var exts = SelectedExtensions();
        if (exts.Count == 0)
        {
            _txtStatus.Text = "（未选择任何文件类型）";
            return;
        }

        var lines = new List<string>();
        int ok = 0;
        foreach (string ext in exts)
        {
            var st = service.Query(ext);
            if (st.IsOurs)
            {
                ok++;
                lines.Add("✔ " + ext);
            }
            else
            {
                lines.Add("✘ " + ext + " → " + (st.CurrentProgId ?? "无"));
            }
        }

        _txtStatus.Text = string.Join(Environment.NewLine, lines);
        _lblSaveInfo.Text = $"已绑定 {ok}/{exts.Count} 个格式";
        _lblSaveInfo.ForeColor = ok == exts.Count
            ? Color.FromArgb(60, 150, 80)
            : Color.FromArgb(200, 120, 40);

        if (showMessage)
            MessageBox.Show(this, _lblSaveInfo.Text, "关联状态", MessageBoxButtons.OK,
                ok == exts.Count ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
    }

    // ------------------------------------------------------------------
    //  日志 / 关于
    // ------------------------------------------------------------------
    private void BuildPage3(TabPage page)
    {
        _txtLog = new TextBox
        {
            Location = new Point(10, 10),
            Size = new Size(736, 470),
            Multiline = true,
            ReadOnly = true,
            ScrollBars = ScrollBars.Vertical,
            Font = new Font("Consolas", 8.5F),
            BackColor = Color.White,
            BorderStyle = BorderStyle.FixedSingle,
            WordWrap = false
        };
        _txtLog.Text = Logger.GetRecent();

        var btnOpenLog = new Button
        {
            Text = "打开日志文件",
            Location = new Point(10, 490),
            Size = new Size(120, 30),
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.White
        };
        btnOpenLog.Click += (_, _) =>
        {
            try { Process.Start("notepad.exe", Logger.LogFilePath); } catch { }
        };

        var btnOpenDir = new Button
        {
            Text = "打开配置目录",
            Location = new Point(140, 490),
            Size = new Size(120, 30),
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.White
        };
        btnOpenDir.Click += (_, _) =>
        {
            try
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = SettingsStore.DirectoryPath,
                    UseShellExecute = true
                });
            }
            catch { }
        };

        var btnOpenPluginLog = new Button
        {
            Text = "打开插件日志",
            Location = new Point(270, 490),
            Size = new Size(120, 30),
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.White
        };
        btnOpenPluginLog.Click += (_, _) =>
        {
            try
            {
                string path = Path.Combine(SettingsStore.DirectoryPath, "plugin.log");
                if (File.Exists(path)) Process.Start("notepad.exe", path);
                else MessageBox.Show(this, "插件日志还不存在。先在 PotPlayer 里使用一次长按功能。",
                    "无日志", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch { }
        };

        var about = new Label
        {
            Text = "v1.0  ·  长按逻辑运行在 PotPlayer 进程内（PPOPlugin.dll），本程序只负责配置与安装；" +
                   "默认打开方式通过写入带合法 Hash 的 UserChoice 修复 Win11 设置失效问题。",
            Location = new Point(400, 486),
            Size = new Size(346, 60),
            ForeColor = Color.FromArgb(130, 136, 150)
        };

        page.Controls.AddRange(new Control[] { _txtLog, btnOpenLog, btnOpenDir, btnOpenPluginLog, about });
    }

    private void OnLogLine(string line)
    {
        if (IsDisposed) return;
        try
        {
            if (!IsHandleCreated || !Visible) return;
            BeginInvoke(new Action(() =>
            {
                if (_txtLog.IsDisposed) return;
                _txtLog.AppendText(line + Environment.NewLine);
            }));
        }
        catch { }
    }

    // ------------------------------------------------------------------
    //  数据
    // ------------------------------------------------------------------
    public void LoadFromSettings(AppSettings s)
    {
        _chkEnabled.Checked = s.Enabled;
        _numDelay.Value = Math.Clamp(s.HoldDelayMs, (int)_numDelay.Minimum, (int)_numDelay.Maximum);
        _chkOverlay.Checked = s.ShowOverlay;
        _cboSpeedMode.SelectedIndex = (int)s.SpeedMode;
        _numSpeedStep.Value = Math.Clamp((decimal)s.SpeedStep, _numSpeedStep.Minimum, _numSpeedStep.Maximum);

        _bindings.Clear();
        foreach (var b in s.Bindings) _bindings.Add(b.Clone());
        RefreshGrid();

        _txtPath.Text = s.PotPlayerPath;
        _chkAssoc.Checked = s.Association.Enabled;

        var set = new HashSet<string>(s.Association.Extensions, StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < _clbExt.Items.Count; i++)
            _clbExt.SetItemChecked(i, set.Contains(((ExtItem)_clbExt.Items[i]).Ext));

        CheckAssociationStatus(showMessage: false);
    }

    private AppSettings CollectSettings()
    {
        var s = _settings.Clone();

        s.Enabled = _chkEnabled.Checked;
        s.HoldDelayMs = (int)_numDelay.Value;
        s.ShowOverlay = _chkOverlay.Checked;
        s.SpeedMode = (SpeedControlMode)Math.Max(0, _cboSpeedMode.SelectedIndex);
        s.SpeedStep = (double)_numSpeedStep.Value;
        s.PotPlayerPath = _txtPath.Text.Trim();

        s.Bindings = _bindings.Select(b => b.Clone()).ToList();
        s.Association.Enabled = _chkAssoc.Checked;
        s.Association.Extensions = SelectedExtensions();

        return s;
    }

    private void SaveAll(bool fromButton, bool applyAssociations = false)
    {
        var settings = CollectSettings();

        if (settings.Enabled && settings.Bindings.Count == 0)
        {
            MessageBox.Show(this, "请至少保留一个按键绑定，或关闭长按控制。", "提示",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        if (settings.Association.Enabled && settings.Association.Extensions.Count > 0 &&
            !File.Exists(settings.PotPlayerPath))
        {
            MessageBox.Show(this, "请先选择有效的 PotPlayer 程序路径。", "路径无效",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        SettingsStore.Save(settings);
        PluginConfig.Save(settings);

        string message = "设置已保存，插件会即时生效";
        if (applyAssociations)
            message = ApplyAssociations(settings);

        _lblSaveInfo.Text = message;
        _lblSaveInfo.ForeColor = Color.FromArgb(60, 150, 80);

        if (fromButton)
            Logger.Info("设置已保存：" + message);
    }

    private string ApplyAssociations(AppSettings settings)
    {
        if (!File.Exists(settings.PotPlayerPath))
            return "PotPlayer 路径无效";

        var service = new FileAssociationService(settings.PotPlayerPath);
        var results = service.ApplyAll(settings.Association.Extensions);
        int ok = results.Count(r => r.Success);
        foreach (var r in results.Where(r => !r.Success))
            Logger.Warn($"绑定失败 {r.Extension}：{r.Message}");

        return ok == results.Count
            ? $"已绑定 {ok} 个文件格式"
            : $"绑定完成 {ok}/{results.Count}，其它格式请查看日志";
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            Logger.LineAdded -= OnLogLine;
            _tip.Dispose();
        }
        base.Dispose(disposing);
    }
}

