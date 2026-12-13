using System.Windows;
using System.Windows.Input;

namespace PPM03
{
    public partial class MainWindow : Window
    {
        private bool _databaseReady;

        public MainWindow()
        {
            InitializeComponent();
            Loaded += MainWindow_Loaded;
        }

        private async void MainWindow_Loaded(object sender, RoutedEventArgs e)
        {
            await InitializeDatabaseAsync();
        }

        private async void LoginButton_Click(object sender, RoutedEventArgs e)
        {
            await SignInAsync();
        }

        private async void Input_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter && LoginButton.IsEnabled)
            {
                await SignInAsync();
            }
        }

        private async Task SignInAsync()
        {
            if (!_databaseReady)
            {
                await InitializeDatabaseAsync();
                if (!_databaseReady)
                {
                    return;
                }
            }

            StatusText.Text = string.Empty;
            LoginButton.IsEnabled = false;

            try
            {
                var user = await DatabaseService.AuthenticateAsync(
                    UsernameTextBox.Text.Trim(),
                    PasswordBox.Password);

                if (user is null)
                {
                    StatusText.Foreground = new System.Windows.Media.SolidColorBrush(
                        System.Windows.Media.Color.FromRgb(180, 35, 24));
                    StatusText.Text = "Неверный логин или пароль.";
                    return;
                }

                var archive = new ArchiveWindow(user.Username);
                Application.Current.MainWindow = archive;
                archive.Show();
                Close();
            }
            catch (Exception exception)
            {
                StatusText.Foreground = new System.Windows.Media.SolidColorBrush(
                    System.Windows.Media.Color.FromRgb(180, 35, 24));
                StatusText.Text = $"Не удалось выполнить вход: {exception.Message}";
            }
            finally
            {
                LoginButton.IsEnabled = true;
                LoginButton.Content = "Войти";
            }
        }

        private async Task InitializeDatabaseAsync()
        {
            LoginButton.IsEnabled = false;
            UsernameTextBox.IsEnabled = false;
            PasswordBox.IsEnabled = false;
            LoginButton.Content = "Подготовка базы данных...";
            StatusText.Foreground = new System.Windows.Media.SolidColorBrush(
                System.Windows.Media.Color.FromRgb(113, 107, 121));
            StatusText.Text = "Создание базы данных и загрузка примеров...";

            try
            {
                await DatabaseService.InitializeAsync();
                _databaseReady = true;
                StatusText.Text = "База данных готова к работе.";
                LoginButton.Content = "Войти";
                UsernameTextBox.IsEnabled = true;
                PasswordBox.IsEnabled = true;
            }
            catch (Exception exception)
            {
                StatusText.Foreground = new System.Windows.Media.SolidColorBrush(
                    System.Windows.Media.Color.FromRgb(180, 35, 24));
                StatusText.Text = $"Не удалось подготовить базу данных: {exception.Message}";
                LoginButton.Content = "Повторить подключение";
            }
            finally
            {
                LoginButton.IsEnabled = true;
            }
        }
    }
}