using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects; 
using Microsoft.Extensions.DependencyInjection;
using CoWorkly.Services;

namespace CoWorkly
{
    public partial class LoginWindow : Window
    {
        private bool _isLoginTab = true;

        public LoginWindow()
        {
            InitializeComponent();
            Loaded += (_, _) => UpdateIndicator(false);

            // Плашка вкладок подстраивается под ширину при изменении размера окна
            SizeChanged += (_, _) => UpdateIndicator(false);
        }


        private void TitleBar_MouseDown(object sender, MouseButtonEventArgs e)
        {
            
            if (e.ClickCount == 2) { ToggleMaximize(); return; }
            if (e.LeftButton == MouseButtonState.Pressed) DragMove();
        }

        private void Minimize_Click(object sender, RoutedEventArgs e)
            => WindowState = WindowState.Minimized;

        private void Maximize_Click(object sender, RoutedEventArgs e) => ToggleMaximize();

        private void Close_Click(object sender, RoutedEventArgs e) => Close();

        private void ToggleMaximize()
            => WindowState = WindowState == WindowState.Maximized
                ? WindowState.Normal
                : WindowState.Maximized;

        protected override void OnStateChanged(EventArgs e)
        {
            base.OnStateChanged(e);
            if (WindowState == WindowState.Maximized)
            {
                Root.CornerRadius = new CornerRadius(0);
                Root.Clip = null;
                Root.Effect = null;
            }
            else
            {
                Root.CornerRadius = new CornerRadius(12);
                Root.Clip = new RectangleGeometry(new Rect(0, 0, 10000, 10000), 12, 12);
                Root.Effect = new DropShadowEffect
                {
                    Color = (Color)FindResource("ShadowColor"),   // цвет из Themes/Colors.xaml
                    BlurRadius = 42,
                    ShadowDepth = 0,
                    Opacity = 0.18
                };
            }
        }


        private void OpenAccount_Click(object sender, RoutedEventArgs e)
        {
            SwitchContent(AccountForm, WelcomePanel, true);
            bool login = sender == OpenLogin;
            SelectTab(login, false);
            AccountForm.UpdateLayout();
            UpdateIndicator(false);
            if (login) LoginUsernameBox.Focus();
            else RegUsernameBox.Focus();
        }

        private void OpenAbout_Click(object sender, RoutedEventArgs e)
        {
            SwitchContent(AboutPanel, WelcomePanel, true);
            AboutBack.Focus();
        }

        private void Welcome_Click(object sender, RoutedEventArgs e)
        {
            SwitchContent(WelcomePanel, sender == AboutBack ? AboutPanel : AccountForm, true);
            if (sender == AboutBack) OpenAbout.Focus();
            else if (_isLoginTab) OpenLogin.Focus();
            else OpenRegistration.Focus();
        }

        private void LoginTab_Click(object sender, RoutedEventArgs e) => SelectTab(true, true);
        private void RegTab_Click(object sender, RoutedEventArgs e) => SelectTab(false, true);

        private void SelectTab(bool login, bool animate)
        {
            if (_isLoginTab == login && animate) return;
            _isLoginTab = login;
            FormTitle.Text = login ? "Вход в аккаунт" : "Регистрация";

            LoginTabBtn.Tag = login ? "Active" : null;
            RegTabBtn.Tag = login ? null : "Active";

            UpdateIndicator(animate);

            if (login) SwitchContent(LoginPanel, RegPanel, animate);
            else SwitchContent(RegPanel, LoginPanel, animate);
        }

        private void UpdateIndicator(bool animate)
        {
            if (TabsHost.ActualWidth <= 0) return;

            double half = TabsHost.ActualWidth / 2.0;
            TabIndicator.Width = half;

            double targetX = _isLoginTab ? 0 : half;

            if (!animate)
            {
                IndicatorTranslate.BeginAnimation(TranslateTransform.XProperty, null);
                IndicatorTranslate.X = targetX;
                return;
            }

            var anim = new DoubleAnimation(targetX, TimeSpan.FromMilliseconds(320))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            };
            IndicatorTranslate.BeginAnimation(TranslateTransform.XProperty, anim);
        }

        //  Crossfade между панелями 

        private static void SwitchContent(FrameworkElement show, FrameworkElement hide, bool animate)
        {
            hide.IsEnabled = false;
            show.IsEnabled = true;
            show.Visibility = Visibility.Visible;
            show.BeginAnimation(UIElement.OpacityProperty, null);
            show.Opacity = 1;
            var slide = new TranslateTransform();
            show.RenderTransform = slide;

            hide.Visibility = Visibility.Collapsed;
            if (!animate || !SystemParameters.ClientAreaAnimation) return;

            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            var duration = TimeSpan.FromMilliseconds(260);
            show.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, duration)
                { EasingFunction = ease, FillBehavior = FillBehavior.Stop });
            slide.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(10, 0, duration)
                { EasingFunction = ease, FillBehavior = FillBehavior.Stop });
        }

        //  Вход 

        private void Login_Click(object sender, RoutedEventArgs e)
        {
            ClearLoginErrors();

            using var scope = App.ServiceProvider.CreateScope();
            var auth = scope.ServiceProvider.GetRequiredService<AuthService>();

            var result = auth.Login(LoginUsernameBox.Text, LoginPasswordBox.Password);

            if (!result.Success)
            {
                ShowError(LoginUsernameError, result.UsernameError);
                ShowError(LoginPasswordError, result.PasswordError);
                if (!string.IsNullOrEmpty(result.GeneralError))
                    LoginError.Text = result.GeneralError;
                return;
            }

            CompleteSignIn(result.User!);
            OpenMainWindow();
        }

        // registration 

        private void Register_Click(object sender, RoutedEventArgs e)
        {
            ClearRegisterErrors();

            using var scope = App.ServiceProvider.CreateScope();
            var auth = scope.ServiceProvider.GetRequiredService<AuthService>();

            var result = auth.Register(
                RegUsernameBox.Text, RegEmailBox.Text,
                RegPasswordBox.Password, RegConfirmBox.Password);

            if (!result.Success)
            {
                ShowError(RegUsernameError, result.UsernameError);
                ShowError(RegEmailError, result.EmailError);
                ShowError(RegPasswordError, result.PasswordError);
                ShowError(RegConfirmError, result.ConfirmError);
                if (!string.IsNullOrEmpty(result.GeneralError))
                    RegError.Text = result.GeneralError;
                return;
            }

            CompleteSignIn(result.User!);
            ShowRegistrationSuccess(result.User!.Username);
        }

        private void ShowRegistrationSuccess(string username)
        {
            AccountForm.IsEnabled = false;
            WelcomeMessage.Text = $"Добро пожаловать, {username}!";
            RegistrationSuccess.Visibility = Visibility.Visible;
            ContinueButton.Focus();
        }

        private void Continue_Click(object sender, RoutedEventArgs e) => OpenMainWindow();

        private static void ShowError(TextBlock block, string? message)
        {
            block.Text = message ?? string.Empty;
            block.Visibility = string.IsNullOrEmpty(message)
                ? Visibility.Collapsed : Visibility.Visible;
        }

        private void ClearLoginErrors()
        {
            LoginError.Text = string.Empty;
            ShowError(LoginUsernameError, null);
            ShowError(LoginPasswordError, null);
        }

        private void ClearRegisterErrors()
        {
            RegError.Text = string.Empty;
            ShowError(RegUsernameError, null);
            ShowError(RegEmailError, null);
            ShowError(RegPasswordError, null);
            ShowError(RegConfirmError, null);
        }

        private void CompleteSignIn(CoWorkly.Models.User user)
        {
            try { RememberedLogin.Local.Save(user); }
            catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException or System.Security.Cryptography.CryptographicException)
            {
                System.Windows.MessageBox.Show(this, "Вход выполнен. При следующем запуске может потребоваться пароль.",
                    "Не удалось запомнить вход", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            Session.SignIn(user);
        }

        private void OpenMainWindow()
        {
            new MainWindow().Show();
            Close();
        }
    }
}
