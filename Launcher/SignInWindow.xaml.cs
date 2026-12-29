using System.Windows;

using static SidneyHarbour.Ui;

namespace SidneyHarbour;

public partial class SignInWindow : Window
{
    private readonly CancellationTokenSource lifetime = new();

    internal SignInWindow()
    {
        InitializeComponent();
        Loaded += (_, _) => Email.Focus();
        Closed += (_, _) => { lifetime.Cancel(); Secret.Clear(); };
    }

    private async void OnSignIn(object sender, RoutedEventArgs e)
    {
        if (!Submit.IsEnabled) return;
        if (string.IsNullOrWhiteSpace(Email.Text) || Secret.Password.Length == 0)
        {
            Error.Text = T("Enter your email and password.", "Ingresa tu correo y contraseña.");
            return;
        }
        Error.Text = "";
        Submit.Content = T("Signing in…", "Iniciando sesión…");
        Submit.IsEnabled = Email.IsEnabled = Secret.IsEnabled = false;
        try
        {
            await HarbourAccount.SignInAsync(Email.Text, Secret.Password, lifetime.Token, HarbourAccount.SessionPath);
            if (!lifetime.IsCancellationRequested) DialogResult = true;
        }
        catch (InvalidOperationException ex) { Error.Text = ex.Message; }
        catch (Exception) { Error.Text = T("Sign-in failed. Check your connection or sign in inside the game.", "Revisa tu conexión o inicia sesión dentro del juego."); }
        finally
        {
            Secret.Clear();
            Submit.Content = T("Sign in", "Iniciar sesión");
            Submit.IsEnabled = Email.IsEnabled = Secret.IsEnabled = true;
        }
    }
}
