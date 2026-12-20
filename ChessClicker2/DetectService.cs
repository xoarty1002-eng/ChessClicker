using Serilog;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace ChessClicker2
{
    public class DetectService
    {
        public int? TopLeftX { get; set; }
        public int? TopLeftY { get; set; }
        public int? BottomRightX { get; set; }
        public int? BottomRightY { get; set; }
        public void Set(int x, int y, int role)
        {
            switch (role)
            {
                case 0:
                    TopLeftX = x;
                    TopLeftY = y;
                    Log.Information($"Set top left {x}, {y}");
                    break;

                case 1:
                    BottomRightX = x;
                    BottomRightY = y;
                    Log.Information($"Set bottom right {x}, {y}");
                    VerifyNatural();
                    VerifySquare();
                    break;

                default:
                    throw new ArgumentOutOfRangeException(nameof(role), "Invalid corner role.");
            }
        }
        public void VerifyNatural(int minSize = 100)
        {
            if((int)TopLeftX >= (int)BottomRightX || (int)TopLeftY >= (int)BottomRightY)
            {
                Log.Information("Calibrated square is not natural");
                BottomRightX = (int)TopLeftX + minSize;
                BottomRightY = (int)TopLeftY + minSize;
                Log.Information("Set default");
            }
        }
        public void VerifySquare()
        {
            int width = (int)BottomRightX - (int)TopLeftX;
            int height = (int)BottomRightY - (int)TopLeftY;

            if (width != height)
            {
                Log.Information("Calibrated area ({Width}x{Height}) is not a square", width, height);

                int side = Math.Max(width, height);
                BottomRightX = (int)TopLeftX + side;
                BottomRightY = (int)TopLeftY + side;

                Log.Information("Adjusted to {Side}x{Side} square", side, side);
            }
        }
        public bool IsCalibrated()
        {
            if (TopLeftX == null || TopLeftY == null || BottomRightX == null || BottomRightY == null)
                return false;
            return true;
        }
    }
}
