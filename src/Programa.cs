using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using Microsoft.Win32;
using WF = System.Windows.Forms;

namespace TelemetriaCanopolis
{
    // Tarea de Windows que abre el programa con permiso de administrador sin preguntar cada vez.
    static class Tarea
    {
        public const string Nombre = "Telemetria Canopolis";
        static dynamic Carpeta() { dynamic s = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service")); s.Connect(); return s.GetFolder("\\"); }
        public static void Crear(bool conWindows)
        {
            dynamic s = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service")); s.Connect();
            dynamic d = s.NewTask(0); d.RegistrationInfo.Description = "Vigila la telemetría de los programas (Telemetría Canópolis).";
            d.Principal.UserId = Motor.Sid; d.Principal.LogonType = 3; d.Principal.RunLevel = 1;
            d.Settings.DisallowStartIfOnBatteries = false; d.Settings.StopIfGoingOnBatteries = false; d.Settings.ExecutionTimeLimit = "PT0S"; d.Settings.MultipleInstances = 2; d.Settings.Priority = 7;
            dynamic t = d.Triggers.Create(9); t.UserId = Motor.Sid; t.Delay = "PT15S"; t.Enabled = conWindows;
            dynamic a = d.Actions.Create(0); a.Path = Assembly.GetExecutingAssembly().Location; a.Arguments = "--bandeja";
            s.GetFolder("\\").RegisterTaskDefinition(Nombre, d, 6, null, null, 3, "D:(A;;FA;;;BA)(A;;FA;;;SY)(A;;GRGX;;;IU)");
        }
        public static void Borrar() { try { Carpeta().DeleteTask(Nombre, 0); } catch (Exception) { } }
        public static bool Correr() { try { Carpeta().GetTask(Nombre).Run(null); return true; } catch (Exception) { return false; } }
        public static bool IniciaConWindows
        {
            get { try { return (bool)Carpeta().GetTask(Nombre).Definition.Triggers.Item(1).Enabled; } catch (Exception) { return false; } }
            set { Crear(value); }
        }
    }

    // Lo que sigue trabajando con la ventana cerrada: vigila, cuida los bloqueos, actualiza las listas y avisa.
    class Guardian : IDisposable
    {
        public readonly Vigia Vigia = new Vigia(); public volatile List<Fila> Filas = new List<Fila>(); public volatile List<Instalado> Instalados = new List<Instalado>();
        public event Action Abrir, Cerrar; public event Action Listo;
        readonly object turno = new object(); readonly HashSet<string> dichos = new HashSet<string>(); WF.NotifyIcon icono; WF.ToolStripMenuItem pausa; Timer reloj; int minuto; bool primera = true;
        static string Dichos => Path.Combine(Listas.Carpeta, "avisados.txt");

        public void MostrarIcono()
        {
            using (var s = Application.GetResourceStream(new Uri("pack://application:,,,/icono.ico")).Stream) icono = new WF.NotifyIcon { Icon = new Icon(s, WF.SystemInformation.SmallIconSize), Text = "Telemetría Canópolis", Visible = true };
            var m = new WF.ContextMenuStrip { Font = new Font("Verdana", 9) }; m.Items.Add("Abrir", null, (s, e) => Abrir?.Invoke());
            pausa = new WF.ToolStripMenuItem("Pausar la vigilancia", null, (s, e) => { bool p = Vigia.Activo; Task.Run(() => Pausar(p)); }); m.Items.Add(pausa); m.Items.Add(new WF.ToolStripSeparator()); m.Items.Add("Salir", null, (s, e) => Cerrar?.Invoke());
            m.Opening += (s, e) => pausa.Text = Vigia.Activo ? "Pausar la vigilancia" : "Reanudar la vigilancia";
            icono.ContextMenuStrip = m; icono.MouseClick += (s, e) => { if (e.Button == WF.MouseButtons.Left) Abrir?.Invoke(); }; icono.BalloonTipClicked += (s, e) => Abrir?.Invoke();
        }
        public void Empezar()
        {
            try { if (File.Exists(Dichos)) foreach (var l in File.ReadAllLines(Dichos)) dichos.Add(l); } catch (IOException) { }
            Motor.BuscarAntivirus(); CambiaronBloqueos(); Vigia.Empezar();
            Parallel.ForEach(Listas.Todas, l => l.Actualizar(false));
            Instalados = Motor.LeerInstalados(); Recalcular(); Limpiar(); Listo?.Invoke();
            reloj = new Timer(_ => { if (Monitor.TryEnter(turno)) try { CadaMinuto(); } catch (Exception) { } finally { Monitor.Exit(turno); } }, null, 20000, 60000);
        }
        static void Limpiar() { System.Runtime.GCSettings.LargeObjectHeapCompactionMode = System.Runtime.GCLargeObjectHeapCompactionMode.CompactOnce; GC.Collect(); }
        public void CambiaronBloqueos() => Vigia.Bloqueados = new HashSet<string>(Sitios.Bloqueados().Keys, StringComparer.OrdinalIgnoreCase);

        // Vuelve a analizar sin perder lo que el usuario ya había marcado o desmarcado.
        readonly object analisis = new object();
        public void Recalcular()
        {
            lock (analisis)
            {
                var antes = Filas.GroupBy(f => f.Nombre).ToDictionary(g => g.Key, g => g.First()); var n = Motor.Revisar(Instalados, Vigia.Foto());
                foreach (var f in n)
                    if (antes.TryGetValue(f.Nombre, out var v) && v.Estado == f.Estado)
                    {
                        foreach (var s in f.Lugares) { var w = v.Lugares.FirstOrDefault(x => x.Dominio == s.Dominio); if (w != null && !s.Bloqueado) s.Marcado = w.Marcado; }
                        if (f.P != null || f.Lugares.Count(s => s.Grupo == 1) == v.Lugares.Count(s => s.Grupo == 1)) f.Marcado = v.Marcado;
                    }
                Filas = n;
            }
        }
        public void CadaMinuto()
        {
            if (minuto % 60 == 59) { Parallel.ForEach(Listas.Todas, l => l.Actualizar(false)); Instalados = Motor.LeerInstalados(); }
            if (minuto % 10 == 0) { Motor.BuscarAntivirus(); CuidarBloqueos(); }
            minuto++; Vigia.Ubicar(Instalados.Select(i => i.Carpeta)); Recalcular();
            var nuevos = Filas.Where(f => f.P == null && f.Estado == Estado.Activo && f.Lugares.Any(s => s.Grupo == 1) && dichos.Add("envia|" + f.Nombre)).Select(f => f.Nombre).ToList();
            // La primera vez habría una lluvia de avisos: se resume en uno.
            if (nuevos.Count > 0) { Avisar(nuevos.Count == 1 ? nuevos[0] + " envía telemetría" : nuevos.Count + " programas envían telemetría", nuevos.Count == 1 ? "Haz clic para ver a dónde y decidir si lo bloqueas." : string.Join(", ", nuevos.Take(4)) + (nuevos.Count > 4 ? "…" : "")); Anotar(); }
            if (primera) { primera = false; Limpiar(); }
        }
        public void CuidarBloqueos()
        {
            bool solo = Motor.Ajuste("Reaplicar", 0) == 1; var r = Motor.Reactivados(); var b = Sitios.Borrados();
            foreach (var k in dichos.Where(d => d.StartsWith("volvio|") && !r.Any(p => d == "volvio|" + p.Id) && !(d == "volvio|sitios" && b.Count > 0)).ToList()) dichos.Remove(k);
            foreach (var p in r)
            {
                if (solo) { bool ok = Motor.Ejecutar(true, new[] { p }) == 0; if (ok || dichos.Add("volvio|" + p.Id)) Avisar(p.Nombre + " se había encendido", ok ? "Lo volví a bloquear." : "No pude bloquearlo otra vez: " + Motor.Error(p.Id)); }
                else if (dichos.Add("volvio|" + p.Id)) Avisar(p.Nombre + " se volvió a encender", "Haz clic para bloquearlo otra vez.");
            }
            if (b.Count > 0)
            {
                bool ok = false; if (solo) try { Sitios.Reponer(); ok = true; } catch (Exception) { }
                if (ok || dichos.Add("volvio|sitios")) Avisar("Algo borró el bloqueo de " + (b.Count == 1 ? "1 sitio" : b.Count + " sitios"), ok ? "Lo volví a poner." : "Haz clic para revisarlo. Puede haber sido tu antivirus.");
            }
            CambiaronBloqueos(); Anotar();
        }
        void Anotar() { try { File.WriteAllLines(Dichos, dichos); } catch (IOException) { } }
        public string UltimoAviso;
        void Avisar(string t, string d) { UltimoAviso = t + ". " + d; if (icono != null && Motor.Ajuste("Avisos", 1) == 1) try { icono.ShowBalloonTip(8000, t, d, WF.ToolTipIcon.None); } catch (Exception) { } }
        public void AvisarOculto() { if (dichos.Add("oculto")) { Avisar("Sigo vigilando", "Me encuentras junto al reloj. Para cerrarme del todo usa Salir en el menú del ícono."); Anotar(); } }
        public void Pausar(bool p) { if (p) Vigia.Dispose(); else Vigia.Empezar(); }
        public void Dispose() { reloj?.Dispose(); Vigia.Dispose(); if (icono != null) { icono.Visible = false; icono.Dispose(); } }
    }

    static class Inicio
    {
        const string Mostrar = @"Local\TelemetriaCanopolisMostrar", Acabar = @"Local\TelemetriaCanopolisSalir", T = "Telemetría Canópolis";
        static bool EsAdmin() { using (var i = WindowsIdentity.GetCurrent()) return new WindowsPrincipal(i).IsInRole(WindowsBuiltInRole.Administrator); }
        static bool Senal(string n) { try { using (var e = EventWaitHandle.OpenExisting(n, EventWaitHandleRights.Modify | EventWaitHandleRights.Synchronize)) return e.Set(); } catch (Exception) { return false; } }
        static EventWaitHandle Crear(string n)
        {
            var s = new EventWaitHandleSecurity(); s.AddAccessRule(new EventWaitHandleAccessRule(new SecurityIdentifier(WellKnownSidType.InteractiveSid, null), EventWaitHandleRights.Modify | EventWaitHandleRights.Synchronize, AccessControlType.Allow));
            s.AddAccessRule(new EventWaitHandleAccessRule(new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null), EventWaitHandleRights.FullControl, AccessControlType.Allow));
            return new EventWaitHandle(false, EventResetMode.AutoReset, n, out _, s);
        }

        [STAThread]
        static int Main(string[] args)
        {
#if PRUEBA
            if (args.Length > 0 && args[0] == "--prueba") { Prueba.Correr(args[1]); return 0; }
#endif
            string orden = args.Length > 0 ? args[0] : "";
            // Órdenes del instalador
            if (orden == "--salir") { if (Senal(Acabar)) for (int i = 0; i < 60 && Viva(); i++) Thread.Sleep(250); return 0; }
            if (orden == "--registrar") { Tarea.Crear(args.Length > 1 && args[1] == "1"); return 0; }
            if (orden == "--deshacer-todo") { Vigia.Restablecer(); return Motor.DeshacerTodo(); }
            if (orden == "--quitar") { Tarea.Borrar(); Vigia.Restablecer(); return 0; }

            if (!EsAdmin())
            {
                if (Senal(Mostrar)) return 0;                                   // ya está junto al reloj
                if (Tarea.Correr()) for (int i = 0; i < 60; i++) { Thread.Sleep(250); if (Senal(Mostrar)) return 0; }
                try { Process.Start(new ProcessStartInfo(Assembly.GetExecutingAssembly().Location) { UseShellExecute = true, Verb = "runas" }); } catch (System.ComponentModel.Win32Exception) { }
                return 0;
            }
            using (var unico = new Mutex(true, @"Local\TelemetriaCanopolis", out bool primero))
            {
                if (!primero) { Senal(Mostrar); return 0; }
                using (var ver = Crear(Mostrar)) using (var fin = Crear(Acabar))
                {
                    var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                    app.DispatcherUnhandledException += (s, e) => { MessageBox.Show("Algo falló: " + e.Exception.Message, T); e.Handled = true; };
                    Vigia.Restablecer(); Listas.Preparar();
                    var g = new Guardian(); var v = new Ventana(g); bool pedida = orden != "--bandeja";
                    void Abrir() { v.Ver(0); v.Show(); if (v.WindowState == WindowState.Minimized) v.WindowState = WindowState.Normal; v.Activate(); }
                    void Cerrar() { v.Salir = true; g.Dispose(); app.Shutdown(); }
                    g.Abrir += Abrir; g.Cerrar += Cerrar; g.Listo += () => app.Dispatcher.BeginInvoke(new Action(() => { if (v.IsVisible) v.Ver(0); }));
                    app.SessionEnding += (s, e) => { v.Salir = true; g.Dispose(); };
                    ThreadPool.RegisterWaitForSingleObject(ver, (o, t) => app.Dispatcher.BeginInvoke(new Action(Abrir)), null, -1, false);
                    ThreadPool.RegisterWaitForSingleObject(fin, (o, t) => app.Dispatcher.BeginInvoke(new Action(Cerrar)), null, -1, true);
                    app.Startup += (s, e) => { g.MostrarIcono(); if (pedida) Abrir(); Task.Run(() => { try { g.Empezar(); } catch (Exception x) { app.Dispatcher.BeginInvoke(new Action(() => MessageBox.Show("No pude empezar a vigilar: " + x.Message, T))); } }); };
                    app.Run();
                }
                unico.ReleaseMutex();
            }
            return 0;
        }
        static bool Viva() { try { using (Mutex.OpenExisting(@"Local\TelemetriaCanopolis", MutexRights.Synchronize)) return true; } catch (Exception) { return false; } }
    }
}
