#if PRUEBA
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace TelemetriaCanopolis
{
    // Solo existe en la compilación de prueba; no va en el programa que se entrega.
    static class Prueba
    {
        static StreamWriter w; static int malos;
        static void Di(string s) { w.WriteLine(s); w.Flush(); }
        static void Debe(bool ok, string s) { if (!ok) malos++; Di((ok ? "BIEN " : "MAL  ") + s); }
        static Dictionary<string, string> Foto()
        {
            var r = new Dictionary<string, string>();
            foreach (var p in Catalogo.Todos) foreach (var a in p.Acciones) { string v; try { v = a.Existe ? a.Leer() : "no existe"; } catch (Exception e) { v = "error " + e.Message; } r[p.Id + "|" + a.Clave] = v; }
            r["hosts"] = File.ReadAllText(Path.Combine(Environment.SystemDirectory, @"drivers\etc\hosts")); return r;
        }
        static void Capturar(Ventana v, string archivo)
        {
            v.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle); var e = (FrameworkElement)v.Content;
            var b = new RenderTargetBitmap((int)e.ActualWidth, (int)e.ActualHeight, 96, 96, PixelFormats.Pbgra32); b.Render(e);
            var c = new PngBitmapEncoder(); c.Frames.Add(BitmapFrame.Create(b)); using (var f = File.Create(archivo)) c.Save(f);
        }
        public static void Correr(string[] args)
        {
            string dir = args[0]; Directory.CreateDirectory(dir); w = new StreamWriter(Path.Combine(dir, "resultado.txt"));
            try { Todo(dir); } catch (Exception e) { malos++; Di("ERROR " + e); }
            Di("FALLOS: " + malos); w.Close(); Environment.Exit(malos == 0 ? 0 : 1);
        }
        static void Todo(string dir)
        {
            Listas.Preparar();
            Parallel.ForEach(Listas.Todas, l => l.Actualizar(true)); foreach (var l in Listas.Todas) Debe(l.Estado == "Al día" && l.Sitios.Count > 10, l.Nombre + ": " + l.Sitios.Count + " " + l.Estado);
            Parallel.ForEach(Listas.Todas, l => l.Actualizar(true)); Debe(Listas.Todas.All(l => l.Estado == "Al día" && l.Sitios.Count > 10), "segunda descarga (sin cambios)");
            var x = Listas.Todas[3]; int antes = x.Sitios.Count; x.Url = "https://raw.githubusercontent.com/nada/nada/main/nada"; x.Actualizar(true); Debe(x.Sitios.Count == antes && x.Estado.Contains("copia"), "lista caída conserva copia: " + x.Estado); x.Url = x.Original; x.Actualizar(true); Debe(x.Estado == "Al día", "lista recuperada");
            Debe(Listas.Buscar("telemetry.nvidia.com")?.Grupo == 1, "nvidia es telemetría"); Debe(Listas.Buscar("canopolis.info") == null, "canopolis.info limpio"); Debe(Sitios.PorQueNo("settings-win.data.microsoft.com") != null, "microsoft no va a hosts");
            Motor.BuscarAntivirus(); Di("Antivirus: " + Motor.Antivirus); var ins = Motor.LeerInstalados(); Debe(ins.Count > 5, "instalados: " + ins.Count);
            using (var c = new System.Diagnostics.Eventing.Reader.EventLogConfiguration("Microsoft-Windows-DNS-Client/Operational")) Di("registro DNS antes: " + c.IsEnabled);
            var v = new Vigia(); v.Empezar(); Thread.Sleep(4000);
            // Un programa cualquiera (curl) que se conecta solo a un sitio de telemetría y a uno normal.
            string cu = @"C:\pruebatele\curl.exe"; Directory.CreateDirectory(@"C:\pruebatele"); File.Copy(Path.Combine(Environment.SystemDirectory, "curl.exe"), cu, true);
            foreach (var u in new[] { "https://telemetry.nvidia.com", "https://example.com", "https://example.org", "https://example.net" }) { var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(cu, "-s -m 8 --retry 2 --retry-delay 1 --retry-all-errors -o NUL " + u) { UseShellExecute = false, CreateNoWindow = true }); p.WaitForExit(); lock (w) Di("curl pid " + p.Id + " salida " + p.ExitCode); }
            Thread.Sleep(20000); v.Dispose(); Di("aviso: " + v.Aviso + " " + v.Fallo);
            foreach (var q in v.Vistos.Values) Di("  " + q.Ruta + " [" + q.Servicio + "] abierto=" + q.Abierto + " " + string.Join(", ", q.Sitios.Select(s => s.Key + "x" + s.Value)));
            using (var c = new System.Diagnostics.Eventing.Reader.EventLogConfiguration("Microsoft-Windows-DNS-Client/Operational")) Debe(!c.IsEnabled, "registro DNS quedó apagado");
            var filas = Motor.Revisar(ins, v.Vistos.Values); foreach (var f in filas) Di("  > " + f.Nombre + " | " + f.Archivo + " | " + f.Ruta + " | " + f.Consejo + " | " + f.Estado + " | " + f.Hace);
            var curl = filas.FirstOrDefault(f => f.Archivo == "curl.exe" && f.P == null); Debe(curl != null && curl.Consejo == "Bloquear" && curl.Lugares.Any(s => s.Dominio == "telemetry.nvidia.com" && s.Marcado), "detectó solo al programa que envía telemetría"); Debe(curl != null && new[] { "example.com", "example.org", "example.net" }.All(d => curl.Lugares.Any(s => s.Dominio == d && !s.Marcado)), "sitio normal sin marcar");
            Debe(new Vigia().Vistos.Count == v.Vistos.Count, "lo visto quedó guardado");

            var app = new Application(); Ventana.Minutos = 0; var win = new Ventana(); win.Show(); win.instalados = ins; win.filas = filas; int n = 1;
            void Cap(string s) => Capturar(win, Path.Combine(dir, n++ + "_" + s + ".png"));
            win.PantallaRevisando("Mientras más tiempo, más completo. Lo que se ve queda guardado para la próxima vez.", .62, "Faltan 3 min 48 s     curl.exe  →  telemetry.nvidia.com", () => { }); Cap("Revisando");
            win.Ver(0); Cap("Con_telemetria"); win.Ver(1); Cap("Todo_lo_instalado"); win.Ver(2); Cap("Sospechosos"); win.Ver(0); if (curl != null) win.PantallaDetalle(curl); Cap("Detalle"); win.PantallaListas(); Cap("Listas");

            var foto = Foto(); var ap = filas.Where(f => f.P?.Id != "defender" && f.PuedeBloquear).Where(f => f.P != null || f == curl).ToList(); foreach (var f in ap) f.Marcado = true;
            win.PantallaConfirmar(); Cap("Confirmar");
            foreach (var f in ap) { Motor.Aplicar(f); f.Marcado = false; Debe(f.Estado == Estado.Bloqueado && f.Error == null, "bloqueado " + f.Nombre + " " + f.Estado + " " + f.Error); }
            win.PantallaResultado(ap); Cap("Resultado"); win.PantallaDeshacer(); Cap("Deshacer");
            bool sale; try { sale = System.Net.Dns.GetHostAddresses("telemetry.nvidia.com").Any(i => i.ToString() != "0.0.0.0"); } catch (Exception) { sale = false; } Debe(!sale, "telemetry.nvidia.com cortado"); Debe(System.Net.Dns.GetHostAddresses("example.com").Length > 0, "example.com sigue");
            Motor.Ejecutar(true, new[] { Catalogo.Buscar("defender") }); if (Motor.Antivirus == null) Debe(!Motor.TieneRespaldo("defender"), "defender no se toca sin otro antivirus: " + Motor.Error("defender"));
            foreach (var f in ap) { Motor.Aplicar(f); }   // aplicar dos veces no debe perder el respaldo
            foreach (var f in ap) { Motor.Deshacer(f); Debe(!f.ConRespaldo && f.Error == null, "deshecho " + f.Nombre + " " + f.Error); }
            var fin = Foto(); foreach (var k in foto.Keys) if (foto[k] != fin[k]) Debe(k.StartsWith("windows|T|") ? false : k.Contains("|S|") && foto[k].Split(',')[0] == fin[k].Split(',')[0], "vuelve igual " + k + ": " + foto[k] + " -> " + fin[k]); Debe(foto["hosts"] == fin["hosts"], "hosts idéntico");
        }
    }
}
#endif
