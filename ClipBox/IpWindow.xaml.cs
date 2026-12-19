using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace ClipBox
{
    public partial class IpWindow : Window
    {
        public IpWindow(string localUrl)
        {
            InitializeComponent();
            IpAddressText.Text = string.IsNullOrWhiteSpace(localUrl) ? "http://127.0.0.1:5178" : localUrl;
            Native.RoundCorners(this);
            RenderQrMatrix(IpAddressText.Text);
        }

        private void RenderQrMatrix(string payload)
        {
            QrCanvas.Children.Clear();
            const int size = 25;
            bool[,] matrix = new bool[size, size];

            void DrawFinder(int ox, int oy)
            {
                for (int y = -1; y <= 7; y++)
                for (int x = -1; x <= 7; x++)
                {
                    int px = ox + x, py = oy + y;
                    if (px < 0 || py < 0 || px >= size || py >= size) continue;
                    bool border = x == 0 || x == 6 || y == 0 || y == 6;
                    bool center = x >= 2 && x <= 4 && y >= 2 && y <= 4;
                    matrix[py, px] = border || center;
                }
            }

            DrawFinder(0, 0);
            DrawFinder(size - 7, 0);
            DrawFinder(0, size - 7);

            byte[] bytes = Encoding.UTF8.GetBytes(payload);
            int bitIndex = 0;
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                bool reserved = (x < 9 && y < 9) || (x >= size - 8 && y < 9) || (x < 9 && y >= size - 8);
                if (reserved) continue;
                byte b = bytes[bitIndex % bytes.Length];
                int bit = (b >> (7 - (bitIndex % 8))) & 1;
                matrix[y, x] = (bit ^ ((x + y) % 2)) == 1;
                bitIndex++;
            }

            double cell = QrCanvas.Width / size;
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                if (!matrix[y, x]) continue;
                var rect = new Rectangle { Width = cell + 0.4, Height = cell + 0.4, Fill = Brushes.Black };
                Canvas.SetLeft(rect, x * cell);
                Canvas.SetTop(rect, y * cell);
                QrCanvas.Children.Add(rect);
            }
        }

        private void CopyIp_Click(object sender, RoutedEventArgs e)
        {
            try { Clipboard.SetText(IpAddressText.Text); } catch { }
        }

        private void Close_Click(object sender, RoutedEventArgs e) => Close();
    }
}
