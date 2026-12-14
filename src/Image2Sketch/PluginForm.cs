using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using SolidWorks.Interop.sldworks;

namespace Image2Sketch
{
    public sealed class PluginForm : Form
    {
        private readonly ISldWorks _swApp;
        private readonly IModelDoc2 _model;
        private readonly PictureBox _pictureBox;
        private readonly TextBox _pathBox;
        private readonly ComboBox _modeBox;
        private readonly NumericUpDown _thresholdBox;
        private readonly NumericUpDown _toleranceBox;
        private readonly NumericUpDown _minAreaBox;
        private readonly NumericUpDown _epsilonBox;
        private readonly NumericUpDown _smoothBox;
        private readonly NumericUpDown _widthBox;
        private readonly Label _statusLabel;
        private readonly Timer _refreshTimer;
        private string _imagePath;
        private ProcessedImage _processed;

        public PluginForm(ISldWorks swApp, IModelDoc2 model)
        {
            _swApp = swApp;
            _model = model;

            Text = "Image2Sketch - 图片转闭合草图";
            StartPosition = FormStartPosition.CenterScreen;
            MinimumSize = new Size(900, 620);
            Size = new Size(1120, 760);
            Font = new Font("Microsoft YaHei UI", 9F);
            FormBorderStyle = FormBorderStyle.Sizable;

            Panel leftPanel = new Panel
            {
                Dock = DockStyle.Left,
                Width = 320,
                Padding = new Padding(12),
                AutoScroll = true
            };

            Panel previewPanel = new Panel
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(10)
            };

            _pictureBox = new PictureBox
            {
                Dock = DockStyle.Fill,
                BackColor = Color.FromArgb(242, 242, 242),
                BorderStyle = BorderStyle.FixedSingle,
                SizeMode = PictureBoxSizeMode.Zoom
            };
            previewPanel.Controls.Add(_pictureBox);

            Controls.Add(previewPanel);
            Controls.Add(leftPanel);

            FlowLayoutPanel controls = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.TopDown,
                WrapContents = false,
                AutoScroll = true
            };
            leftPanel.Controls.Add(controls);

            Label title = new Label
            {
                Text = "图片轮廓提取",
                Font = new Font("Microsoft YaHei UI", 15F, FontStyle.Bold),
                AutoSize = true,
                Margin = new Padding(0, 0, 0, 10)
            };
            controls.Controls.Add(title);

            Button openButton = new Button
            {
                Text = "打开图片…",
                Width = 280,
                Height = 34,
                Margin = new Padding(0, 0, 0, 8)
            };
            openButton.Click += OpenImageClicked;
            controls.Controls.Add(openButton);

            _pathBox = new TextBox
            {
                Width = 280,
                ReadOnly = true,
                Margin = new Padding(0, 0, 0, 12)
            };
            controls.Controls.Add(_pathBox);

            controls.Controls.Add(MakeLabel("识别模式"));
            _modeBox = new ComboBox
            {
                Width = 280,
                DropDownStyle = ComboBoxStyle.DropDownList,
                Margin = new Padding(0, 0, 0, 10)
            };
            _modeBox.Items.AddRange(new object[]
            {
                "自动去除边缘背景（推荐）",
                "深色图案 / 浅色背景",
                "浅色图案 / 深色背景",
                "透明 PNG（按 Alpha 通道）"
            });
            _modeBox.SelectedIndex = 0;
            _modeBox.SelectedIndexChanged += SettingsChanged;
            controls.Controls.Add(_modeBox);

            controls.Controls.Add(MakeLabel("黑白阈值（深色 / 浅色模式）"));
            _thresholdBox = MakeNumber(0, 255, 160, 0, 1);
            _thresholdBox.ValueChanged += SettingsChanged;
            controls.Controls.Add(_thresholdBox);

            controls.Controls.Add(MakeLabel("背景颜色容差（自动模式）"));
            _toleranceBox = MakeNumber(0, 255, 32, 0, 1);
            _toleranceBox.ValueChanged += SettingsChanged;
            controls.Controls.Add(_toleranceBox);

            controls.Controls.Add(MakeLabel("忽略小于此面积的碎片（像素²）"));
            _minAreaBox = MakeNumber(0, 1000000, 18, 0, 1);
            _minAreaBox.ValueChanged += SettingsChanged;
            controls.Controls.Add(_minAreaBox);

            controls.Controls.Add(MakeLabel("轮廓简化程度（像素，越大节点越少）"));
            _epsilonBox = MakeNumber(0.1M, 20M, 1.2M, 1, 0.1M);
            _epsilonBox.ValueChanged += SettingsChanged;
            controls.Controls.Add(_epsilonBox);
            controls.Controls.Add(MakeLabel("样条平滑（像素，0 为折线）"));
            _smoothBox = MakeNumber(0, 8, 2.0M, 1, 0.5M);
            _smoothBox.ValueChanged += SettingsChanged;
            controls.Controls.Add(_smoothBox);

            controls.Controls.Add(MakeLabel("最终图案宽度（mm）"));
            _widthBox = MakeNumber(0.1M, 10000M, 50M, 2, 1M);
            controls.Controls.Add(_widthBox);

            Button refreshButton = new Button
            {
                Text = "刷新识别预览",
                Width = 280,
                Height = 34,
                Margin = new Padding(0, 12, 0, 6)
            };
            refreshButton.Click += delegate { RefreshPreview(); };
            controls.Controls.Add(refreshButton);

            _statusLabel = new Label
            {
                Text = "请打开一张 Logo、卡通图案或带透明背景的 PNG。",
                Width = 280,
                Height = 62,
                AutoSize = false,
                ForeColor = Color.DarkSlateGray,
                Margin = new Padding(0, 4, 0, 10)
            };
            controls.Controls.Add(_statusLabel);

            Label hint = new Label
            {
                Text = "生成前：先在 SolidWorks 中选中一个基准面或平面模型面，再打开本工具。\r\n\r\n提示：透明 PNG 的识别效果通常最好；普通白底图可使用自动模式。",
                Width = 280,
                Height = 90,
                AutoSize = false,
                ForeColor = Color.DimGray,
                Margin = new Padding(0, 0, 0, 12)
            };
            controls.Controls.Add(hint);

            Button generateButton = new Button
            {
                Text = "生成到当前零件草图",
                Width = 280,
                Height = 42,
                BackColor = Color.FromArgb(35, 105, 170),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Margin = new Padding(0, 4, 0, 8)
            };
            generateButton.Click += GenerateClicked;
            controls.Controls.Add(generateButton);

            Button closeButton = new Button
            {
                Text = "关闭",
                Width = 280,
                Height = 32
            };
            closeButton.Click += delegate { Close(); };
            controls.Controls.Add(closeButton);

            _refreshTimer = new Timer { Interval = 400 };
            _refreshTimer.Tick += delegate
            {
                _refreshTimer.Stop();
                RefreshPreview();
            };

            FormClosed += delegate
            {
                _refreshTimer.Stop();
                if (_processed != null)
                {
                    _processed.Dispose();
                    _processed = null;
                }
                if (_pictureBox.Image != null)
                {
                    _pictureBox.Image = null;
                }
            };
        }

        private static Label MakeLabel(string text)
        {
            return new Label
            {
                Text = text,
                Width = 280,
                AutoSize = true,
                Margin = new Padding(0, 4, 0, 4)
            };
        }

        private static NumericUpDown MakeNumber(decimal min, decimal max, decimal value, int decimals, decimal increment)
        {
            return new NumericUpDown
            {
                Minimum = min,
                Maximum = max,
                Value = value,
                DecimalPlaces = decimals,
                Increment = increment,
                Width = 280,
                ThousandsSeparator = true,
                Margin = new Padding(0, 0, 0, 8)
            };
        }

        private void OpenImageClicked(object sender, EventArgs e)
        {
            using (OpenFileDialog dialog = new OpenFileDialog())
            {
                dialog.Title = "选择要转换为 SolidWorks 草图的图片";
                dialog.Filter = "图片文件|*.png;*.jpg;*.jpeg;*.bmp;*.tif;*.tiff|所有文件|*.*";
                dialog.Multiselect = false;
                if (dialog.ShowDialog(this) == DialogResult.OK)
                {
                    _imagePath = dialog.FileName;
                    _pathBox.Text = _imagePath;
                    RefreshPreview();
                }
            }
        }

        private void SettingsChanged(object sender, EventArgs e)
        {
            if (!string.IsNullOrEmpty(_imagePath))
            {
                _refreshTimer.Stop();
                _refreshTimer.Start();
            }
        }

        private ExtractionSettings GetSettings()
        {
            return new ExtractionSettings
            {
                Mode = (ExtractionMode)_modeBox.SelectedIndex,
                Threshold = Decimal.ToInt32(_thresholdBox.Value),
                BackgroundTolerance = Decimal.ToInt32(_toleranceBox.Value),
                SmoothPixels = (double)_smoothBox.Value,
                MinAreaPixels = (double)_minAreaBox.Value,
                SimplifyEpsilonPixels = (double)_epsilonBox.Value
            };
        }

        private void RefreshPreview()
        {
            if (string.IsNullOrEmpty(_imagePath) || !File.Exists(_imagePath))
                return;

            try
            {
                ProcessedImage next = ContourProcessor.Process(_imagePath, GetSettings());
                _pictureBox.Image = next.Preview;
                if (_processed != null)
                    _processed.Dispose();
                _processed = next;

                _statusLabel.ForeColor = Color.DarkGreen;
                _statusLabel.Text = string.Format(
                    "识别完成：{0} 条闭合轮廓，约 {1} 个采样点。\r\n图案边界：{2} × {3} px。",
                    _processed.Contours.Count,
                    _processed.TotalVertices,
                    _processed.Bounds.Width,
                    _processed.Bounds.Height);
            }
            catch (Exception ex)
            {
                _statusLabel.ForeColor = Color.DarkRed;
                _statusLabel.Text = "识别失败：" + ex.Message;
                _pictureBox.Image = null;
                if (_processed != null)
                {
                    _processed.Dispose();
                    _processed = null;
                }
            }
        }

        private void GenerateClicked(object sender, EventArgs e)
        {
            if (_refreshTimer.Enabled) { _refreshTimer.Stop(); RefreshPreview(); }
            if (_processed == null)
            {
                MessageBox.Show(this, "请先打开图片并完成轮廓识别。", "Image2Sketch", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            try
            {
                int created = SketchWriter.CreateSketch(_model, _processed, (double)_widthBox.Value);
                MessageBox.Show(this,
                    string.Format("完成！已在当前零件中生成草图。\r\n创建草图实体：{0}\r\n图案宽度：{1:0.##} mm", created, _widthBox.Value),
                    "Image2Sketch", MessageBoxButtons.OK, MessageBoxIcon.Information);
                Close();
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "生成草图失败", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }
    }
}


