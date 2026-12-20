using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.Drawing;
using System.Drawing.Imaging;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using Serilog;
using Serilog.Sinks.RichTextBoxForms;

namespace ChessClicker2
{
    public partial class ChessClickerForm : Form
    {

    [DllImport("user32.dll")]
        static extern short GetAsyncKeyState(int vKey);
        public DetectService SW { get; set; }
        public ChessClickerForm()
        {
            SW = new DetectService();
            // Configure global Serilog logger to write directly to your RichTextBox
            InitializeComponent();
            Log.Logger = new LoggerConfiguration()
                .WriteTo.RichTextBox(LogTextBox)
                .CreateLogger();

            Log.Information("ChessClicker initialized.");
            this.ScreenPictureBox.SizeMode = PictureBoxSizeMode.Zoom;
            Task.Run(() => { while (true) { CaptureDesktop(); Task.Delay(100); }});
        }
        private void CaptureDesktop()
        {
            Rectangle bounds = Screen.PrimaryScreen.Bounds;

            // 1. Use ?? to fall back to screen bounds if null
            int sourceX = SW?.TopLeftX ?? bounds.X;
            int sourceY = SW?.TopLeftY ?? bounds.Y;
            int targetBottomRightX = SW?.BottomRightX ?? bounds.Right;
            int targetBottomRightY = SW?.BottomRightY ?? bounds.Bottom;

            // 2. Calculate exact width and height of the calibrated area
            int width = targetBottomRightX - sourceX;
            int height = targetBottomRightY - sourceY;

            if (width <= 0 || height <= 0) return;

            // 3. Create a bitmap sized strictly to the captured region
            Bitmap screenshot = new Bitmap(width, height, PixelFormat.Format32bppArgb);

            using (Graphics g = Graphics.FromImage(screenshot))
            {
                // Copy from (sourceX, sourceY) on screen to (0, 0) on the bitmap
                g.CopyFromScreen(sourceX, sourceY, 0, 0, new Size(width, height), CopyPixelOperation.SourceCopy);
            }

            this.ScreenPictureBox.Image?.Dispose();
            this.ScreenPictureBox.SizeMode = PictureBoxSizeMode.Zoom; // Prevents PictureBox from clipping the image
            this.ScreenPictureBox.Image = screenshot;
        }

        private async void CalibrateButton_Click(object sender, EventArgs e)
        {
            for (int i = 0; i < 2; i++)
            {
                Log.Information(i==0?"Calibrate top left":"Calibrate bottom right");
                while ((GetAsyncKeyState(0x01) & 0x8000) != 0) await Task.Delay(10);
                while ((GetAsyncKeyState(0x01) & 0x8000) == 0) await Task.Delay(10);
                LogTextBox.Text = $"{Cursor.Position.X}, {Cursor.Position.Y}" + Environment.NewLine + LogTextBox.Text;
                SW.Set(Cursor.Position.X, Cursor.Position.Y, i);
            }
        }

        private void RunButton_Click(object sender, EventArgs e)
        {
            if (!SW.IsCalibrated())
            {
                Log.Information("the screen isn't calibrated, calibrate it before the run.");
                return;
            }
            MouseController.SetCursorPosition(100, 100);
            MouseController.MouseEvent(MouseController.MouseEventFlags.LeftDown);
            MouseController.MouseEvent(MouseController.MouseEventFlags.LeftUp);
        }

        private void SettingsButton_Click(object sender, EventArgs e)
        {
            var SF = new SettingsForm();
            SF.ShowDialog();
        }
    }
}
