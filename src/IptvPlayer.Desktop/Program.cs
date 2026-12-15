using Velopack;

namespace IptvPlayer.Desktop;

public static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        // Moet als eerste draaien: handelt installeren, bijwerken en verwijderen af (en sluit dan meteen af).
        VelopackApp.Build().Run();

        var app = new App();
        app.InitializeComponent();
        app.Run();
    }
}
