using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DesktopDock
{
    public partial class MainWindow : Window
    {
        private readonly string saveFile = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "shortcuts.json");
        private List<string> paths = new();

        public MainWindow()
        {
            InitializeComponent();
            LoadShortcuts();
        }

        // Привязка окна к слою рабочего стола (WorkerW)
        [DllImport("user32.dll")] static extern IntPtr FindWindow(string lpClassName, string lpWindowName);
        [DllImport("user32.dll")] static extern IntPtr SendMessageTimeout(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam, uint fuFlags, uint uTimeout, out IntPtr lpdwResult);
        [DllImport("user32.dll")] static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);
        [DllImport("user32.dll")] static extern IntPtr FindWindowEx(IntPtr hwndParent, IntPtr hwndChildAfter, string lpszClass, string lpszWindow);
        [DllImport("user32.dll")] static extern IntPtr SetParent(IntPtr hWndChild, IntPtr hWndNewParent);
        delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

        private void Window_Loaded(object sender, RoutedEventArgs e)
        {
            IntPtr progman = FindWindow("Progman", null);
            SendMessageTimeout(progman, 0x052C, IntPtr.Zero, IntPtr.Zero, 0, 1000, out _);
            IntPtr workerw = IntPtr.Zero;
            EnumWindows((tophandle, topparamhandle) =>
            {
                if (FindWindowEx(tophandle, IntPtr.Zero, "SHELLDLL_DefView", null) != IntPtr.Zero)
                    workerw = FindWindowEx(IntPtr.Zero, tophandle, "WorkerW", null);
                return true;
            }, IntPtr.Zero);

            if (workerw != IntPtr.Zero)
                SetParent(new WindowInteropHelper(this).Handle, workerw);
        }

        // Перетаскивание самого виджета за фон
        private void Window_MouseLeftButtonDown(object sender, MouseButtonEventArgs e) => DragMove();
        private void Close_Click(object sender, RoutedEventArgs e) => Application.Current.Shutdown();

        // Добавление ярлыков перетаскиванием (Drag & Drop)
        private void Window_Drop(object sender, DragEventArgs e)
        {
            if (e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                string[] files = (string[])e.Data.GetData(DataFormats.FileDrop);
                foreach (var file in files)
                {
                    if (!paths.Contains(file))
                    {
                        paths.Add(file);
                        AddIconToUI(file);
                    }
                }
                SaveShortcuts();
            }
        }

        private void AddIconToUI(string filePath)
        {
            if (!File.Exists(filePath) && !Directory.Exists(filePath)) return;

            // Извлекаем системную иконку файла
            using Icon sysIcon = System.Drawing.Icon.ExtractAssociatedIcon(filePath);
            ImageSource imgSource = Imaging.CreateBitmapSourceFromHIcon(
                sysIcon.Handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());

            var stack = new StackPanel { Width = 76, Margin = new Thickness(4) };
            var img = new System.Windows.Controls.Image { Source = imgSource, Width = 40, Height = 40, Margin = new Thickness(0, 4, 0, 4) };
            var text = new TextBlock
            {
                Text = Path.GetFileNameWithoutExtension(filePath),
                Foreground = System.Windows.Media.Brushes.White,
                FontSize = 11,
                TextAlignment = TextAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            };

            stack.Children.Add(img);
            stack.Children.Add(text);

            var btn = new Button
            {
                Content = stack,
                Background = System.Windows.Media.Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Cursor = Cursors.Hand,
                ToolTip = "ЛКМ — открыть, ПКМ — убрать из виджета"
            };

            // Левый клик — запуск
            btn.Click += (s, e) => Process.Start(new ProcessStartInfo(filePath) { UseShellExecute = true });

            // Правый клик — удаление из виджета
            btn.MouseRightButtonUp += (s, e) =>
            {
                IconsPanel.Children.Remove(btn);
                paths.Remove(filePath);
                SaveShortcuts();
            };

            IconsPanel.Children.Add(btn);
        }

        private void SaveShortcuts() => File.WriteAllText(saveFile, JsonSerializer.Serialize(paths));

        private void LoadShortcuts()
        {
            if (!File.Exists(saveFile)) return;
            paths = JsonSerializer.Deserialize<List<string>>(File.ReadAllText(saveFile)) ?? new();
            foreach (var p in paths) AddIconToUI(p);
        }
    }
}
