using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace ChessClicker2
{
    public class ScreenRecognitions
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
                    break;

                case 1:
                    BottomRightX = x;
                    BottomRightY = y;
                    break;

                default:
                    throw new ArgumentOutOfRangeException(nameof(role), "Invalid corner role.");
            }
        }
    }
}
