using System.ComponentModel;

namespace LauncherIcon;

internal sealed class MainForm : Form
{
    private readonly TextBox _exePathBox;
    private readonly Button _browseExeBtn;
    private readonly PictureBox _currentIconBox;
    private readonly PictureBox _newIconBox;
    private readonly CheckBox _backupCheckBox;
    private readonly Button _applyBtn;
    private readonly Label _statusLabel;

    private readonly byte[]? _embeddedIconBytes;

    public MainForm()
    {
        Text = "LauncherIcon";
        ClientSize = new Size(560, 345);
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        Font = new Font("Segoe UI", 9.5f);
        AllowDrop = true;

        try
        {
            _embeddedIconBytes = IconUpdater.LoadEmbeddedDefaultIconBytes();
            using var ms = new MemoryStream(_embeddedIconBytes);
            Icon = new Icon(ms);
        }
        catch
        {
            // Fallback to default form icon if embedded icon fails to load.
        }

        var headerLabel = new Label
        {
            Text = "Arrastra un archivo .exe aquí o selecciónalo manualmente:",
            Location = new Point(20, 16),
            AutoSize = true,
            ForeColor = Color.FromArgb(64, 64, 64)
        };

        // Group 1: Target .exe
        var exeGroup = new GroupBox
        {
            Text = "1. Archivo ejecutable (.exe)",
            Location = new Point(20, 44),
            Size = new Size(520, 96)
        };

        _currentIconBox = new PictureBox
        {
            Location = new Point(16, 28),
            Size = new Size(48, 48),
            SizeMode = PictureBoxSizeMode.Zoom,
            BorderStyle = BorderStyle.FixedSingle,
            BackColor = Color.White
        };

        _exePathBox = new TextBox
        {
            Location = new Point(76, 40),
            Size = new Size(330, 25),
            PlaceholderText = @"C:\Ruta\Al\Programa.exe"
        };
        _exePathBox.TextChanged += (_, _) => UpdateExePreview();

        _browseExeBtn = new Button
        {
            Text = "Examinar...",
            Location = new Point(416, 38),
            Size = new Size(88, 28)
        };
        _browseExeBtn.Click += (_, _) => BrowseExe();

        exeGroup.Controls.AddRange([_currentIconBox, _exePathBox, _browseExeBtn]);

        // Group 2: Embedded icon preview
        var icoGroup = new GroupBox
        {
            Text = "2. Icono",
            Location = new Point(20, 150),
            Size = new Size(520, 96)
        };

        _newIconBox = new PictureBox
        {
            Location = new Point(16, 24),
            Size = new Size(56, 56),
            SizeMode = PictureBoxSizeMode.Zoom,
            BorderStyle = BorderStyle.FixedSingle,
            BackColor = Color.White
        };

        var embeddedInfoLabel = new Label
        {
            Text = "Este icono se aplicará al archivo ejecutable.",
            Location = new Point(86, 34),
            Size = new Size(418, 40),
            ForeColor = Color.FromArgb(64, 64, 64)
        };

        icoGroup.Controls.AddRange([_newIconBox, embeddedInfoLabel]);

        // Options & Apply
        _backupCheckBox = new CheckBox
        {
            Text = "Crear copia de seguridad (.bak) antes de modificar",
            Location = new Point(20, 262),
            AutoSize = true,
            Checked = true
        };

        _applyBtn = new Button
        {
            Text = "Aplicar",
            Location = new Point(390, 256),
            Size = new Size(150, 34),
            BackColor = Color.FromArgb(0, 120, 212),
            ForeColor = Color.White,
            FlatStyle = FlatStyle.Flat,
            Font = new Font("Segoe UI", 9.5f, FontStyle.Bold),
            Cursor = Cursors.Hand
        };
        _applyBtn.FlatAppearance.BorderSize = 0;
        _applyBtn.Click += (_, _) => ApplyIconChange();

        _statusLabel = new Label
        {
            Text = "Listo. Selecciona un .exe para comenzar.",
            Location = new Point(20, 302),
            Size = new Size(520, 34),
            ForeColor = Color.FromArgb(64, 64, 64)
        };

        Controls.AddRange([headerLabel, exeGroup, icoGroup, _backupCheckBox, _applyBtn, _statusLabel]);

        DragEnter += OnDragEnter;
        DragDrop += OnDragDrop;

        LoadEmbeddedPreview();
    }

    private void OnDragEnter(object? sender, DragEventArgs e)
    {
        if (e.Data?.GetDataPresent(DataFormats.FileDrop) == true)
        {
            e.Effect = DragDropEffects.Copy;
        }
    }

    private void OnDragDrop(object? sender, DragEventArgs e)
    {
        if (e.Data?.GetData(DataFormats.FileDrop) is not string[] files)
        {
            return;
        }

        string? exeFile = files.FirstOrDefault(f =>
            Path.GetExtension(f).Equals(".exe", StringComparison.OrdinalIgnoreCase));

        if (exeFile is not null)
        {
            _exePathBox.Text = exeFile;
        }
    }

    private void BrowseExe()
    {
        using var dialog = new OpenFileDialog
        {
            Title = "Seleccionar archivo ejecutable",
            Filter = "Ejecutables (*.exe)|*.exe"
        };

        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            _exePathBox.Text = dialog.FileName;
        }
    }

    private void UpdateExePreview()
    {
        _currentIconBox.Image?.Dispose();
        _currentIconBox.Image = null;

        string path = _exePathBox.Text.Trim();
        if (!File.Exists(path))
        {
            _applyBtn.Enabled = true;
            return;
        }

        try
        {
            using Icon? icon = Icon.ExtractAssociatedIcon(path);
            if (icon is not null)
            {
                _currentIconBox.Image = icon.ToBitmap();
            }
        }
        catch
        {
            // Ignore preview errors for invalid executables.
        }

        bool alreadyApplied = _embeddedIconBytes is not null
            && IconUpdater.HasIconAlreadyApplied(path, _embeddedIconBytes);

        _applyBtn.Enabled = !alreadyApplied;
        if (alreadyApplied)
        {
            SetStatus("Este .exe ya tiene el icono aplicado.", isError: false, isSuccess: true);
        }
        else
        {
            SetStatus($"Ejecutable cargado: {Path.GetFileName(path)}", isError: false);
        }
    }

    private void LoadEmbeddedPreview()
    {
        if (_embeddedIconBytes is null)
        {
            return;
        }

        try
        {
            using var ms = new MemoryStream(_embeddedIconBytes);
            using var icon = new Icon(ms, 56, 56);
            _newIconBox.Image = icon.ToBitmap();
        }
        catch
        {
            // Ignore preview errors if embedded icon cannot be rendered.
        }
    }

    private void ApplyIconChange()
    {
        string exePath = _exePathBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(exePath) || !File.Exists(exePath))
        {
            SetStatus("Selecciona un archivo .exe válido.", isError: true);
            return;
        }

        byte[] icoBytes;
        try
        {
            icoBytes = _embeddedIconBytes ?? IconUpdater.LoadEmbeddedDefaultIconBytes();
        }
        catch (Exception ex)
        {
            SetStatus($"No se pudo cargar el icono: {ex.Message}", isError: true);
            return;
        }

        bool applied = false;
        try
        {
            _applyBtn.Enabled = false;
            Cursor = Cursors.WaitCursor;

            IconUpdater.ReplaceExeIcon(exePath, icoBytes, _backupCheckBox.Checked);
            applied = true;
            UpdateExePreview();

            SetStatus($"¡Listo! Icono actualizado en '{Path.GetFileName(exePath)}'.", isError: false, isSuccess: true);
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 5)
        {
            SetStatus("Acceso denegado. Cierra el .exe si está abierto o ejecuta como administrador.", isError: true);
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 32)
        {
            SetStatus("El archivo .exe está en uso por otro proceso. Ciérralo e intenta de nuevo.", isError: true);
        }
        catch (Exception ex)
        {
            SetStatus($"Error: {ex.Message}", isError: true);
        }
        finally
        {
            _applyBtn.Enabled = !applied;
            Cursor = Cursors.Default;
        }
    }

    private void SetStatus(string message, bool isError, bool isSuccess = false)
    {
        _statusLabel.Text = message;
        _statusLabel.ForeColor = isError
            ? Color.Firebrick
            : isSuccess
                ? Color.ForestGreen
                : Color.FromArgb(64, 64, 64);
    }
}
