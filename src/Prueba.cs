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
            var c = new JpegBitmapEncoder { QualityLevel = 88 }; c.Frames.Add(BitmapFrame.Create(b)); using (var f = File.Create(archivo)) c.Save(f);
        }
        public static void Correr(string dir)
        {
            Directory.CreateDirectory(dir); w = new StreamWriter(Path.Combine(dir, "resultado.txt"));
            try { Todo(dir); } catch (Exception e) { malos++; Di("ERROR " + e); }
            Di("FALLOS: " + malos); w.Close(); Environment.Exit(malos == 0 ? 0 : 1);
        }
        static void Todo(string dir)
        {
            Listas.Preparar();
            Parallel.ForEach(Listas.Todas, l => l.Actualizar(true)); foreach (var l in Listas.Todas) Debe(l.Estado == "Al día" && l.Cuantos > 10, l.Nombre + ": " + l.Cuantos + " " + l.Estado);
            Parallel.ForEach(Listas.Todas, l => l.Actualizar(true)); Debe(Listas.Todas.All(l => l.Estado == "Al día" && l.Cuantos > 10), "segunda descarga (sin cambios)");
            var x = Listas.Todas[3]; int antes = x.Cuantos; x.Url = "https://raw.githubusercontent.com/nada/nada/main/nada"; x.Actualizar(true); Debe(x.Cuantos == antes && x.Estado.Contains("copia"), "lista caída conserva copia: " + x.Estado); x.Url = x.Original; x.Actualizar(true); Debe(x.Estado == "Al día", "lista recuperada");
            Debe(Listas.Buscar("telemetry.nvidia.com")?.Grupo == 1, "nvidia es telemetría"); Debe(Listas.Buscar("canopolis.info") == null, "canopolis.info limpio"); Debe(Sitios.PorQueNo("settings-win.data.microsoft.com") != null, "microsoft no va a hosts");
            Motor.BuscarAntivirus(); Di("Antivirus: " + Motor.Antivirus); var ins = Motor.LeerInstalados(); Debe(ins.Count > 5, "instalados: " + ins.Count);
            using (var c = new System.Diagnostics.Eventing.Reader.EventLogConfiguration("Microsoft-Windows-DNS-Client/Operational")) Di("registro DNS antes: " + c.IsEnabled);
            var g = new Guardian(); g.Instalados = ins; var v = g.Vigia; v.Empezar(); Thread.Sleep(4000);
            // Un programa cualquiera (curl) que se conecta solo a un sitio de telemetría y a uno normal.
            string cu = @"C:\pruebatele\curl.exe"; Directory.CreateDirectory(@"C:\pruebatele"); File.Copy(Path.Combine(Environment.SystemDirectory, "curl.exe"), cu, true);
            foreach (var u in new[] { "https://telemetry.nvidia.com", "https://example.com", "https://example.org", "https://example.net" }) { var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(cu, "-s -m 8 --retry 2 --retry-delay 1 --retry-all-errors -o NUL " + u) { UseShellExecute = false, CreateNoWindow = true }); p.WaitForExit(); lock (w) Di("curl pid " + p.Id + " salida " + p.ExitCode); }
            Thread.Sleep(20000); Di("aviso: " + v.Aviso + " " + v.Fallo); Debe(v.Recientes(40).Count > 0, "actividad en vivo");
            foreach (var q in v.Foto()) Di("  " + q.Ruta + " [" + q.Servicio + "] abierto=" + q.Abierto + " " + string.Join(", ", q.Sitios.Select(s => s.Key + "x" + s.Value.Veces)));
            g.CadaMinuto(); Di("aviso dado: " + g.UltimoAviso); Debe((g.UltimoAviso ?? "").Contains("telemetría"), "avisó del programa nuevo"); var filas = g.Filas; foreach (var f in filas) Di("  > " + f.Nombre + " | " + f.Archivo + " | " + f.Ruta + " | " + f.Consejo + " | " + f.Estado + " | " + f.Hace);
            var curl = filas.FirstOrDefault(f => f.Archivo == "curl.exe" && f.P == null); Debe(curl != null && curl.Consejo == "Bloquear" && curl.Lugares.Any(s => s.Dominio == "telemetry.nvidia.com" && s.Marcado), "detectó solo al programa que envía telemetría"); Debe(curl != null && new[] { "example.com", "example.org", "example.net" }.All(d => curl.Lugares.Any(s => s.Dominio == d && !s.Marcado)), "sitio normal sin marcar");

            var app = new Application(); var win = new Ventana(g); win.Show(); int n = 1;
            void Cap(string s) => Capturar(win, Path.Combine(dir, n++ + "_" + s + ".jpg"));
            win.Ver(0); Cap("Inicio"); win.Ver(1); Cap("Con_telemetria"); win.Ver(2); Cap("Sospechosos"); win.Ver(3); Cap("Todo_lo_instalado"); if (curl != null) win.PantallaDetalle(curl); Cap("Detalle"); win.PantallaListas(); Cap("Listas"); win.PantallaAjustes(); Cap("Ajustes");

            var foto = Foto(); var ap = filas.Where(f => f.P?.Id != "defender" && f.PuedeBloquear).Where(f => f.P != null || f == curl).ToList(); foreach (var f in ap) f.Marcado = true;
            win.PantallaConfirmar(); Cap("Confirmar");
            foreach (var f in ap) { Motor.Aplicar(f); f.Marcado = false; Debe(f.Estado == Estado.Bloqueado && f.Error == null, "bloqueado " + f.Nombre + " " + f.Estado + " " + f.Error); }
            win.PantallaResultado(ap); Cap("Resultado"); win.PantallaDeshacer(); Cap("Deshacer");
            bool sale; try { sale = System.Net.Dns.GetHostAddresses("telemetry.nvidia.com").Any(i => i.ToString() != "0.0.0.0"); } catch (Exception) { sale = false; } Debe(!sale, "telemetry.nvidia.com cortado"); Debe(System.Net.Dns.GetHostAddresses("example.com").Length > 0, "example.com sigue");
            // El bloqueo se nota: el mismo programa lo intenta otra vez y se cuenta como cortado.
            g.CambiaronBloqueos(); var p2 = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(cu, "-s -m 4 -o NUL https://telemetry.nvidia.com") { UseShellExecute = false, CreateNoWindow = true }); p2.WaitForExit(); Thread.Sleep(7000);
            g.Recalcular(); Debe(g.Filas.Any(f => f.Archivo == "curl.exe" && f.Cortes > 0), "intento cortado contado"); win.Ver(0); Cap("Inicio_bloqueado");
            using (var lr = new System.Diagnostics.Eventing.Reader.EventLogReader(new System.Diagnostics.Eventing.Reader.EventLogQuery("Microsoft-Windows-DNS-Client/Operational", System.Diagnostics.Eventing.Reader.PathType.LogName))) for (var ev = lr.ReadEvent(); ev != null; ev = lr.ReadEvent()) { var ps = string.Join("|", ev.Properties.Select(q => q.Value)); if (ev.ProcessId == p2.Id || ps.Contains("telemetry.nvidia")) Di("EVENTO " + ev.Id + " pid " + ev.ProcessId + " curl2=" + p2.Id + " " + ps); }
            // Algo externo enciende otra vez lo bloqueado y borra el bloqueo de sitios.
            string hs = Path.Combine(Environment.SystemDirectory, @"drivers\etc\hosts"), h0 = File.ReadAllText(hs);
            void Romper() { new AccionServicio("DiagTrack").Restaurar("2,0,1"); File.WriteAllText(hs, foto["hosts"]); }
            Romper(); g.CuidarBloqueos(); Debe((g.UltimoAviso ?? "").Contains("borró"), "avisó: " + g.UltimoAviso); Debe(Motor.Reactivados().Any(p => p.Id == "windows"), "notó que Windows se encendió"); Debe(AccionServicio.Corriendo("DiagTrack"), "sin permiso no lo toca");
            Motor.Ajuste("Reaplicar", true); g.CuidarBloqueos(); Debe(Motor.Reactivados().Count == 0 && !AccionServicio.Corriendo("DiagTrack") && Sitios.Borrados().Count == 0 && File.ReadAllText(hs) == h0, "lo volvió a bloquear solo"); Motor.Ajuste("Reaplicar", false);
            Motor.Ejecutar(true, new[] { Catalogo.Buscar("defender") }); if (Motor.Antivirus == null) Debe(!Motor.TieneRespaldo("defender"), "defender no se toca sin otro antivirus: " + Motor.Error("defender"));
            foreach (var f in ap) { Motor.Aplicar(f); }   // aplicar dos veces no debe perder el respaldo
            foreach (var f in ap) { Motor.Deshacer(f); Debe(!f.ConRespaldo && f.Error == null, "deshecho " + f.Nombre + " " + f.Error); }
            var fin = Foto(); foreach (var k in foto.Keys) if (foto[k] != fin[k]) Debe(k.StartsWith("windows|T|") ? false : k.Contains("|S|") && foto[k].Split(',')[0] == fin[k].Split(',')[0], "vuelve igual " + k + ": " + foto[k] + " -> " + fin[k]); Debe(foto["hosts"] == fin["hosts"], "hosts idéntico");
            foreach (var f in ap.Where(f => f.P?.Id == "firefox" || f == curl)) Motor.Aplicar(f); Debe(Motor.DeshacerTodo() == 0 && !Motor.TieneRespaldo("firefox") && File.ReadAllText(hs) == foto["hosts"], "deshacer todo (desinstalador)");
            int nv = v.Foto().Count; g.Pausar(true); using (var c = new System.Diagnostics.Eventing.Reader.EventLogConfiguration("Microsoft-Windows-DNS-Client/Operational")) Debe(!c.IsEnabled && !v.Activo, "en pausa, registro DNS apagado");
            var otro = new Vigia(); Debe(otro.Foto().Count == nv && otro.Foto().Any(q => q.Sitios.Values.Any(d => d.Cortes > 0)), "lo visto quedó guardado"); g.Dispose();
        }
    }
}
#endif
