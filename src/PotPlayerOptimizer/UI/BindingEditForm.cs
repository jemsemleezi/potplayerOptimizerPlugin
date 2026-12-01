using PotPlayerOptimizer.Core;

namespace PotPlayerOptimizer.UI;

/// <summary>按键绑定编辑对话框（支持自定义按键）。</summary>
public sealed class BindingEditForm : Form
{
    private readonly Label _keyLabel;
    private readonly Button _recordButton;
    private readonly ComboBox _actionBox;
    private readonly NumericUpDown _speedBox;
    private readonly NumericUpDown _fpsBox;
    private readonly Label _speedLabel;
    private readonly Label _fpsLabel;
    private readonly Label _hint;

    private int _vk;
    private uint _mods;
    private bool _capturing;

    public KeyBinding Binding { get; }

    public BindingEditForm(KeyBinding? existing)
    {
        Binding = existing?.Clone() ?? new KeyBinding { Vk = 0x27, Mods = 0, Action = HoldAction.Speed, Speed = 3.0 };
        _vk = Binding.Vk;
        _mods = Binding.Mods;

        Text = existing == null ? "添加快捷键" : "编辑快捷键";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(480, 320);
        Font = new Font("Microsoft YaHei UI", 9F);
        BackColor = Color.FromArgb(248, 249, 251);
        KeyPreview = true;

        var title = new Label
        {
            Text = "按键",
            Location = new Point(20, 16),
            AutoSize = true,
            ForeColor = Color.FromArgb(90, 96, 110)
        };

        _keyLabel = new Label
        {
            Location = new Point(20, 38),
            Size = new Size(440, 54),
            TextAlign = ContentAlignment.MiddleCenter,
            Font = new Font("Microsoft YaHei UI", 18F, FontStyle.Bold),
            BackColor = Color.White,
            ForeColor = Color.FromArgb(30, 34, 44),
            BorderStyle = BorderStyle.FixedSingle,
            Text = KeyNames.Describe(_vk, _mods)
        };

        _recordButton = new Button
        {
            Text = "点击这里，然后按下要使用的按键",
            Location = new Point(20, 100),
            Size = new Size(440, 34),
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(255, 244, 230),
            ForeColor = Color.FromArgb(190, 110, 0)
        };
        _recordButton.FlatAppearance.BorderColor = Color.FromArgb(255, 190, 120);
        _recordButton.Click += (_, _) => StartCapture();

        var actionLabel = new Label
        {
            Text = "长按动作",
            Location = new Point(20, 150),
            AutoSize = true,
            ForeColor = Color.FromArgb(90, 96, 110)
        };

        _actionBox = new ComboBox
        {
            Location = new Point(20, 172),
            Width = 200,
            DropDownStyle = ComboBoxStyle.DropDownList
        };
        _actionBox.Items.AddRange(new object[]
        {
            "倍速播放（松开恢复）",
            "连续快退",
            "逐帧倒放（暂停倒放，松开恢复播放）"
        });
        _actionBox.SelectedIndex = (int)Binding.Action;
        _actionBox.SelectedIndexChanged += (_, _) => UpdateFields();

        _speedLabel = new Label
        {
            Text = "目标倍速",
            Location = new Point(250, 150),
            AutoSize = true,
            ForeColor = Color.FromArgb(90, 96, 110)
        };
        _speedBox = new NumericUpDown
        {
            Location = new Point(250, 172),
            Width = 100,
            DecimalPlaces = 1,
            Minimum = 0.5m,
            Maximum = 12.0m,
            Increment = 0.5m,
            Value = (decimal)Math.Clamp(Binding.Speed, 0.5, 12.0)
        };

        _fpsLabel = new Label
        {
            Text = "倒放帧率 (fps)",
            Location = new Point(250, 150),
            AutoSize = true,
            Visible = false,
            ForeColor = Color.FromArgb(90, 96, 110)
        };
        _fpsBox = new NumericUpDown
        {
            Location = new Point(250, 172),
            Width = 100,
            Minimum = 2,
            Maximum = 60,
            Value = Math.Clamp(Binding.Fps, 2, 60),
            Visible = false
        };

        _hint = new Label
        {
            Location = new Point(20, 210),
            Size = new Size(440, 44),
            ForeColor = Color.FromArgb(120, 126, 140)
        };

        var ok = new Button
        {
            Text = "确定",
            DialogResult = DialogResult.OK,
            Location = new Point(280, 268),
            Size = new Size(86, 32)
        };
        ok.Click += (_, _) => Commit();

        var cancel = new Button
        {
            Text = "取消",
            DialogResult = DialogResult.Cancel,
            Location = new Point(374, 268),
            Size = new Size(86, 32)
        };

        Controls.AddRange(new Control[]
        {
            title, _keyLabel, _recordButton, actionLabel, _actionBox,
            _speedLabel, _speedBox, _fpsLabel, _fpsBox, _hint, ok, cancel
        });

        AcceptButton = ok;
        CancelButton = cancel;
        UpdateFields();
    }

    private void StartCapture()
    {
        _capturing = true;
        _recordButton.Text = "请按下按键…（按 Esc 取消）";
        _recordButton.BackColor = Color.FromArgb(255, 226, 226);
        _recordButton.Focus();
        AcceptButton = null;
    }

    private void EndCapture()
    {
        _capturing = false;
        _recordButton.Text = "点击这里，然后按下要使用的按键";
        _recordButton.BackColor = Color.FromArgb(255, 244, 230);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (_capturing)
        {
            e.Handled = true;
            e.SuppressKeyPress = true;

            if (e.KeyCode == Keys.Escape)
            {
                EndCapture();
                return;
            }

            Keys key = e.KeyCode;
            if (key is Keys.ControlKey or Keys.ShiftKey or Keys.Menu or Keys.LWin or Keys.RWin or Keys.LControlKey
                or Keys.RControlKey or Keys.LShiftKey or Keys.RShiftKey or Keys.LMenu or Keys.RMenu
                or Keys.None or Keys.ProcessKey)
                return;

            _vk = (int)key;
            _mods = KeyNames.ToPluginMods((uint)e.Modifiers);   // 存成插件格式 1/2/4/8
            _keyLabel.Text = KeyNames.Describe(_vk, _mods);
            EndCapture();
            AcceptButton = Controls.OfType<Button>().FirstOrDefault(b => b.Text == "确定");
            return;
        }

        base.OnKeyDown(e);
    }

    private void UpdateFields()
    {
        var action = (HoldAction)_actionBox.SelectedIndex;
        bool speed = action == HoldAction.Speed;
        bool reverse = action == HoldAction.Reverse;

        _speedLabel.Visible = speed;
        _speedBox.Visible = speed;
        _fpsLabel.Visible = reverse;
        _fpsBox.Visible = reverse;

        _hint.Text = action switch
        {
            HoldAction.Speed => "按住按键时加速到目标倍速，松开后恢复。适合快速看网课/剧情。",
            HoldAction.Rewind => "按住时连续后退（相当于一直按 ←），按得越久越快。",
            HoldAction.Reverse => "按住时暂停并逐帧倒放，松开后回到按住前的播放状态。\n倒放流畅度取决于视频编码（4K/HEVC 可能较慢）。",
            _ => ""
        };
    }

    private void Commit()
    {
        Binding.Vk = _vk;
        Binding.Mods = _mods;
        Binding.Action = (HoldAction)_actionBox.SelectedIndex;
        Binding.Speed = (double)_speedBox.Value;
        Binding.Fps = (int)_fpsBox.Value;
    }
}
