using System;
using System.Threading;
using System.Windows;

namespace TelemetriaCanopolis
{
    static class Inicio
    {
        [STAThread]
        static void Main(string[] args)
        {
#if PRUEBA
            if (args.Length > 0) { Prueba.Correr(args); return; }
#endif
            using (var unico = new Mutex(true, "TelemetriaCanopolis", out bool primero))
            {
                if (!primero) { MessageBox.Show("Telemetría Canópolis ya está abierto.", "Telemetría Canópolis"); return; }
                var app = new Application();
                app.DispatcherUnhandledException += (s, e) => { MessageBox.Show("Algo falló: " + e.Exception.Message, "Telemetría Canópolis"); e.Handled = true; };
                Vigia.Restablecer(); Listas.Preparar();
                app.Run(new Ventana());
            }
        }
    }
}
