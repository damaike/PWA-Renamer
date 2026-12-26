using System;
using System.Windows;

namespace PwaRename
{
    public static class Program
    {
        [STAThread]
        public static void Main(string[] args)
        {
            var app = new Application();
            app.ShutdownMode = ShutdownMode.OnMainWindowClose;

            var service = new PwaService();
            var window = new MainWindow(service);
            app.Run(window);
        }
    }
}
