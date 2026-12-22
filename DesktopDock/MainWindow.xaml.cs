using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DesktopDock
{
    [DataContract]
    public class TabData
    {
        [DataMember]
        public string Name { get; set; } = "Основное";

        [DataMember]
        public List<string> Items { get; set; } = new List<string>();
    }

    [DataContract]
    public class AppConfig
    {
        [DataMember]
        public double Left { get; set; } = double.NaN;

        [DataMember]
        public double Top { get; set; } = double.NaN;

        [DataMember]
        public List<TabData> Tabs { get; set; } = new List<TabData>();
    }

    public partial class MainWindow : Window
    {
        private readonly string saveDirectory;
        private readonly string storageDirectory;
        private readonly string saveFile;
        private readonly Dictionary<string, ImageSource> iconCache = new Dictionary<string, ImageSource>(StringComparer.OrdinalIgnoreCase);

        private AppConfig config = new AppConfig();
        private int activeTabIndex = 0;

        public MainWindow()
        {
            InitializeComponent();
            this.DragOver += Window_DragOver;

            saveDirectory = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "DesktopDock");
            storageDirectory = Path.Combine(saveDirectory, "Storage");
            saveFile = Path.Combine(saveDirectory, "shortcuts.json");

            Directory.CreateDirectory(storageDirectory);

            LoadData();
            RestoreWindowPosition();
            RenderTabs();
            RenderItems();
        }

        private static readonly IntPtr HWND_BOTTOM = new IntPtr(1);
        private const uint SWP_NOSIZE = 0x0001;
        private const uint SWP_NOMOVE = 0x0002;
        private const uint SWP_NOACTIVATE = 0x0010;
        private const int GWL_EXSTYLE = -20;
        private const int WS_EX_TOOLWINDOW = 0x00000080;

        [DllImport("user32.dll")]
        private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

        [DllImport("user32.dll")]
        private static extern int GetWindowLong(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll")]
        private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);

        [DllImport("user32.dll")]
        private static extern bool DestroyIcon(IntPtr hIcon);

        private void RestoreWindowPosition()
        {
            if (!double.IsNaN(config.Left) && !double.IsNaN(config.Top))
            {
                double maxRight = SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth - 60;
                double maxBottom = SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight - 60;

                if (config.Left >= SystemParameters.VirtualScreenLeft && config.Left <= maxRight &&
                    config.Top >= SystemParameters.VirtualScreenTop && config.Top <= maxBottom)
                {
                    this.Left = config.Left;
                    this.Top = config.Top;
                    return;
                }
            }

            this.Left = SystemParameters.WorkArea.Right - this.Width - 24;
            this.Top = 24;
        }
        private void Window_Loaded(object sender, RoutedEventArgs e)
        {
            IntPtr hWnd = new WindowInteropHelper(this).Handle;
            int exStyle = GetWindowLong(hWnd, GWL_EXSTYLE);
            SetWindowLong(hWnd, GWL_EXSTYLE, exStyle | WS_EX_TOOLWINDOW);
            SendToBottom();
        }

        private void SendToBottom()
        {
            IntPtr hWnd = new WindowInteropHelper(this).Handle;
            SetWindowPos(hWnd, HWND_BOTTOM, 0, 0, 0, 0, SWP_NOSIZE | SWP_NOMOVE | SWP_NOACTIVATE);
        }

        protected override void OnActivated(EventArgs e)
        {
            base.OnActivated(e);
            SendToBottom();
        }

        private void Window_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton == MouseButton.Left && e.ButtonState == MouseButtonState.Pressed)
            {
                try
                {
                    DragMove();
                    config.Left = this.Left;
                    config.Top = this.Top;
                    SaveData();
                }
                catch { }
                SendToBottom();
            }
        }

        private void Close_Click(object sender, RoutedEventArgs e)
        {
            config.Left = this.Left;
            config.Top = this.Top;
            SaveData();
            Application.Current.Shutdown();
        }

        private bool IsShortcutFile(string path)
        {
            if (!File.Exists(path)) return false;
            string ext = Path.GetExtension(path).ToLowerInvariant();
            return ext == ".lnk" || ext == ".url";
        }

        private void Window_DragOver(object sender, DragEventArgs e)
        {
            if (e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                var files = e.Data.GetData(DataFormats.FileDrop) as string[];
                if (files != null && files.Any(IsShortcutFile))
                {
                    e.Effects = DragDropEffects.Move;
                    e.Handled = true;
                    return;
                }
            }

            e.Effects = DragDropEffects.None;
            e.Handled = true;
        }

        private void RenderTabs()
        {
            TabsPanel.Children.Clear();

            for (int i = 0; i < config.Tabs.Count; i++)
            {
                int index = i;
                bool isActive = index == activeTabIndex;

                var tabBorder = new Border
                {
                    Background = isActive
                        ? new SolidColorBrush(System.Windows.Media.Color.FromArgb(65, 255, 255, 255))
                        : new SolidColorBrush(System.Windows.Media.Color.FromArgb(20, 255, 255, 255)),
                    CornerRadius = new CornerRadius(6),
                    Padding = new Thickness(10, 4, 10, 4),
                    Margin = new Thickness(0, 0, 5, 0),
                    Cursor = Cursors.Hand,
                    ToolTip = "Клик — открыть, двойной клик — переименовать, ПКМ — удалить вкладку"
                };

                var tabText = new TextBlock
                {
                    Text = config.Tabs[index].Name,
                    Foreground = isActive ? System.Windows.Media.Brushes.White : new SolidColorBrush(System.Windows.Media.Color.FromArgb(180, 255, 255, 255)),
                    FontSize = 12,
                    FontWeight = isActive ? FontWeights.SemiBold : FontWeights.Normal,
                    VerticalAlignment = VerticalAlignment.Center
                };

                tabBorder.Child = tabText;

                tabBorder.MouseLeftButtonDown += (s, e) =>
                {
                    e.Handled = true;
                    if (e.ClickCount == 2)
                    {
                        StartRenameTab(tabBorder, index);
                    }
                    else
                    {
                        activeTabIndex = index;
                        RenderTabs();
                        RenderItems();
                    }
                };

                if (config.Tabs.Count > 1)
                {
                    var menu = new ContextMenu();
                    var deleteItem = new MenuItem { Header = "Удалить вкладку (вернуть ярлыки)" };
                    deleteItem.Click += (s, e) =>
                    {
                        foreach (var itemPath in config.Tabs[index].Items.ToList())
                        {
                            RestoreShortcutToDesktop(itemPath);
                            iconCache.Remove(itemPath);
                        }

                        config.Tabs.RemoveAt(index);
                        if (activeTabIndex >= config.Tabs.Count)
                            activeTabIndex = config.Tabs.Count - 1;
                        SaveData();
                        RenderTabs();
                        RenderItems();
                    };
                    menu.Items.Add(deleteItem);
                    tabBorder.ContextMenu = menu;
                }

                TabsPanel.Children.Add(tabBorder);
            }
        }
        private void StartRenameTab(Border tabBorder, int index)
        {
            var box = new TextBox
            {
                Text = config.Tabs[index].Name,
                FontSize = 12,
                MinWidth = 60,
                Padding = new Thickness(2, 0, 2, 0),
                Background = new SolidColorBrush(System.Windows.Media.Color.FromRgb(45, 45, 45)),
                Foreground = System.Windows.Media.Brushes.White,
                BorderThickness = new Thickness(1),
                BorderBrush = System.Windows.Media.Brushes.Gray
            };

            void FinishRename(bool save)
            {
                if (save && !string.IsNullOrWhiteSpace(box.Text))
                {
                    config.Tabs[index].Name = box.Text.Trim();
                    SaveData();
                }
                RenderTabs();
            }

            box.KeyDown += (s, e) =>
            {
                if (e.Key == Key.Enter) FinishRename(true);
                else if (e.Key == Key.Escape) FinishRename(false);
            };
            box.LostFocus += (s, e) => FinishRename(true);

            tabBorder.Child = box;
            box.Focus();
            box.SelectAll();
        }

        private void AddTab_Click(object sender, RoutedEventArgs e)
        {
            config.Tabs.Add(new TabData { Name = "Вкладка " + (config.Tabs.Count + 1) });
            activeTabIndex = config.Tabs.Count - 1;
            SaveData();
            RenderTabs();
            RenderItems();

            var lastBorder = TabsPanel.Children.OfType<Border>().LastOrDefault();
            if (lastBorder != null)
                StartRenameTab(lastBorder, activeTabIndex);
        }

        private void Window_Drop(object sender, DragEventArgs e)
        {
            if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;

            var files = e.Data.GetData(DataFormats.FileDrop) as string[];
            if (files != null)
            {
                var currentItems = config.Tabs[activeTabIndex].Items;
                bool addedAny = false;

                foreach (var file in files)
                {
                    if (!IsShortcutFile(file)) continue;

                    string storedPath = MoveShortcutToStorage(file);
                    if (!string.IsNullOrEmpty(storedPath) && !currentItems.Contains(storedPath))
                    {
                        currentItems.Add(storedPath);
                        addedAny = true;
                    }
                }

                if (addedAny)
                {
                    SaveData();
                    RenderItems();
                }
            }
        }

        private string MoveShortcutToStorage(string filePath)
        {
            if (filePath.StartsWith(storageDirectory, StringComparison.OrdinalIgnoreCase))
                return filePath;

            try
            {
                Directory.CreateDirectory(storageDirectory);
                string ext = Path.GetExtension(filePath);
                string fileName = Path.GetFileName(filePath);
                string destPath = Path.Combine(storageDirectory, fileName);

                int counter = 1;
                while (File.Exists(destPath))
                {
                    string nameOnly = Path.GetFileNameWithoutExtension(fileName);
                    destPath = Path.Combine(storageDirectory, nameOnly + "_" + counter + ext);
                    counter++;
                }

                File.Move(filePath, destPath);
                return destPath;
            }
            catch
            {
                try
                {
                    string destPath = Path.Combine(storageDirectory, Path.GetFileName(filePath));
                    File.Copy(filePath, destPath, true);
                    return destPath;
                }
                catch
                {
                    return string.Empty;
                }
            }
        }

        private void RestoreShortcutToDesktop(string storedPath)
        {
            if (!File.Exists(storedPath)) return;
            if (!storedPath.StartsWith(storageDirectory, StringComparison.OrdinalIgnoreCase)) return;

            try
            {
                string desktopPath = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
                string fileName = Path.GetFileName(storedPath);
                string destPath = Path.Combine(desktopPath, fileName);

                int counter = 1;
                while (File.Exists(destPath))
                {
                    string nameOnly = Path.GetFileNameWithoutExtension(fileName);
                    string ext = Path.GetExtension(fileName);
                    destPath = Path.Combine(desktopPath, nameOnly + "_" + counter + ext);
                    counter++;
                }

                File.Move(storedPath, destPath);
            }
            catch { }
        }

        private ImageSource GetCachedIcon(string filePath)
        {
            if (iconCache.TryGetValue(filePath, out ImageSource cached))
                return cached;

            using (Icon sysIcon = System.Drawing.Icon.ExtractAssociatedIcon(filePath))
            {
                if (sysIcon == null) return null;

                IntPtr hIcon = sysIcon.Handle;
                try
                {
                    BitmapSource imgSource = Imaging.CreateBitmapSourceFromHIcon(
                        hIcon, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                    imgSource.Freeze();
                    iconCache[filePath] = imgSource;
                    return imgSource;
                }
                finally
                {
                    DestroyIcon(hIcon);
                }
            }
        }

        private void RenderItems()
        {
            ItemsListPanel.Children.Clear();
            var currentItems = config.Tabs[activeTabIndex].Items;

            EmptyHintText.Visibility = currentItems.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

            foreach (var filePath in currentItems)
            {
                AddRowToUI(filePath);
            }
        }

        private void AddRowToUI(string filePath)
        {
            if (!File.Exists(filePath)) return;

            ImageSource imgSource = GetCachedIcon(filePath);
            if (imgSource == null) return;

            var rowPanel = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };

            var img = new System.Windows.Controls.Image
            {
                Source = imgSource,
                Width = 18,
                Height = 18,
                Margin = new Thickness(0, 0, 8, 0),
                VerticalAlignment = VerticalAlignment.Center
            };

            var text = new TextBlock
            {
                Text = Path.GetFileNameWithoutExtension(filePath),
                Foreground = System.Windows.Media.Brushes.White,
                FontSize = 13,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            };

            rowPanel.Children.Add(img);
            rowPanel.Children.Add(text);

            var rowBorder = new Border
            {
                Child = rowPanel,
                Background = System.Windows.Media.Brushes.Transparent,
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(8, 6, 8, 6),
                Margin = new Thickness(0, 0, 0, 2),
                Cursor = Cursors.Hand,
                ToolTip = "ЛКМ — открыть, ПКМ — вернуть на рабочий стол"
            };

            rowBorder.MouseEnter += (s, e) =>
                rowBorder.Background = new SolidColorBrush(System.Windows.Media.Color.FromArgb(30, 255, 255, 255));
            rowBorder.MouseLeave += (s, e) =>
                rowBorder.Background = System.Windows.Media.Brushes.Transparent;

            rowBorder.MouseLeftButtonUp += (s, e) =>
            {
                e.Handled = true;
                try
                {
                    Process.Start(new ProcessStartInfo(filePath) { UseShellExecute = true });
                }
                catch (Exception ex)
                {
                    MessageBox.Show("Не удалось открыть ярлык:\n" + ex.Message, "DesktopDock", MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            };

            var menu = new ContextMenu();
            var restoreItem = new MenuItem { Header = "Вернуть на рабочий стол" };
            restoreItem.Click += (s, e) =>
            {
                RestoreShortcutToDesktop(filePath);
                iconCache.Remove(filePath);
                config.Tabs[activeTabIndex].Items.Remove(filePath);
                SaveData();
                RenderItems();
            };
            menu.Items.Add(restoreItem);
            rowBorder.ContextMenu = menu;

            ItemsListPanel.Children.Add(rowBorder);
        }

        private void SaveData()
        {
            Directory.CreateDirectory(saveDirectory);
            string tempFile = saveFile + ".tmp";

            var serializer = new DataContractJsonSerializer(typeof(AppConfig));
            using (var fs = File.Create(tempFile))
            {
                serializer.WriteObject(fs, config);
            }

            if (File.Exists(saveFile))
                File.Delete(saveFile);

            File.Move(tempFile, saveFile);
        }

        private void LoadData()
        {
            if (File.Exists(saveFile))
            {
                try
                {
                    var serializer = new DataContractJsonSerializer(typeof(AppConfig));
                    using (var fs = File.OpenRead(saveFile))
                    {
                        var loaded = serializer.ReadObject(fs) as AppConfig;
                        if (loaded != null && loaded.Tabs != null && loaded.Tabs.Count > 0)
                        {
                            config = loaded;
                            return;
                        }
                    }
                }
                catch
                {
                    try
                    {
                        string backupFile = saveFile + ".bak_" + DateTime.Now.ToString("yyyyMMdd_HHmmss");
                        File.Copy(saveFile, backupFile, true);
                    }
                    catch { }
                }
            }

            config = new AppConfig
            {
                Tabs = new List<TabData> { new TabData { Name = "Основное" } }
            };
        }
    }
}
