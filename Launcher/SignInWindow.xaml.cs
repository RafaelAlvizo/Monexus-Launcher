using System.Windows;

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
            Error.Text = "Enter your email and password.";
            return;
        }
        Error.Text = "";
        Submit.Content = "Signing in…";
        Submit.IsEnabled = Email.IsEnabled = Secret.IsEnabled = false;
        try
        {
            await HarbourAccount.SignInAsync(Email.Text, Secret.Password, lifetime.Token, HarbourAccount.SessionPath);
            if (!lifetime.IsCancellationRequested) DialogResult = true;
        }
        catch (InvalidOperationException ex) { Error.Text = ex.Message; }
        catch (Exception) { Error.Text = "Sign-in failed. Check your connection or sign in inside the game."; }
        finally
        {
            Secret.Clear();
            Submit.Content = "Sign in";
            Submit.IsEnabled = Email.IsEnabled = Secret.IsEnabled = true;
        }
    }
}
