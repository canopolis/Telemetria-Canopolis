using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.Eventing.Reader;
using System.IO;
using System.Linq;
using System.Management;
using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Microsoft.Win32;

namespace TelemetriaCanopolis
{
    class Dato { public int Veces, Cortes; public DateTime Primera = DateTime.Now, Ultima = DateTime.Now; }
    class Reciente { public DateTime Hora; public string Programa, Sitio; public bool Cortado; }
    class Visto
    {
        public string Ruta, Servicio = ""; public bool Abierto;
        public Dictionary<string, Dato> Sitios = new Dictionary<string, Dato>(StringComparer.OrdinalIgnoreCase);
    }

    // Anota qué programa se conecta y a dónde. No lee el contenido ni envía nada.
    class Vigia : IDisposable
    {
        const string Registro = "Microsoft-Windows-DNS-Client/Operational", Clave = @"SOFTWARE\Canopolis\Telemetria";
        static readonly string Archivo = Path.Combine(Listas.Carpeta, "vistos.txt");
        readonly Dictionary<string, Visto> Vistos = new Dictionary<string, Visto>(StringComparer.OrdinalIgnoreCase);
        readonly LinkedList<Reciente> recientes = new LinkedList<Reciente>();
        public volatile HashSet<string> Bloqueados = new HashSet<string>();
        public string Aviso, Fallo; public DateTime Desde; public bool Activo => reloj != null; bool cambio;
        public List<Visto> Foto() { lock (llave) { Unir(); return Vistos.Values.Select(v => new Visto { Ruta = v.Ruta, Servicio = v.Servicio, Abierto = v.Abierto, Sitios = v.Sitios.ToDictionary(s => s.Key, s => new Dato { Veces = s.Value.Veces, Cortes = s.Value.Cortes, Primera = s.Value.Primera, Ultima = s.Value.Ultima }, StringComparer.OrdinalIgnoreCase) }).ToList(); } }
        public List<Reciente> Recientes(int n) { lock (llave) return recientes.Take(n).ToList(); }
        public void Olvidar() { lock (llave) { Vistos.Clear(); recientes.Clear(); Guardar(); } }
        readonly object llave = new object(), turno = new object();
        readonly Dictionary<int, string> rutas = new Dictionary<int, string>();
        readonly Dictionary<int, string> servicios = new Dictionary<int, string>();
        readonly Dictionary<string, string> nombres = new Dictionary<string, string>();
        readonly HashSet<string> conexiones = new HashSet<string>();
        readonly int yo = Process.GetCurrentProcess().Id; int dnscache = -1, vuelta;
        readonly List<(int pid, string sitio, DateTime hora)> pendientes = new List<(int pid, string sitio, DateTime hora)>();
        EventLogWatcher oyente; ManagementEventWatcher arranques; Timer reloj;

        public Vigia() { Cargar(); }

        public void Empezar()
        {
            if (Activo) return;
            Desde = DateTime.Now; Aviso = Fallo = null; LeerServicios();
            foreach (var p in Process.GetProcesses()) using (p) Ruta(p.Id);
            // Avisa en cuanto arranca un programa, para reconocer también los que duran un instante.
            try { arranques = new ManagementEventWatcher("SELECT ProcessID, ProcessName FROM Win32_ProcessStartTrace"); arranques.EventArrived += (s, e) => { try { Ruta(Convert.ToInt32(e.NewEvent["ProcessID"]), e.NewEvent["ProcessName"] as string); } catch (Exception) { } }; arranques.Start(); } catch (Exception e) { Fallo = e.Message; }
            try
            {
                using (var c = new EventLogConfiguration(Registro))
                    if (!c.IsEnabled) { using (var k = Registry.LocalMachine.CreateSubKey(Clave)) k.SetValue("RegistroDns", 1); c.IsEnabled = true; c.SaveChanges(); }
                oyente = new EventLogWatcher(new EventLogQuery(Registro, PathType.LogName, "*[System[(EventID=3008)]]"));
                oyente.EventRecordWritten += (s, e) => { try { using (e.EventRecord) if (e.EventRecord != null) Dns(e.EventRecord); } catch (Exception) { } };
                oyente.Enabled = true;
            }
            catch (Exception e) { Aviso = "Windows no dejó ver los nombres de los sitios: " + e.Message; }
            reloj = new Timer(_ => { if (Monitor.TryEnter(turno)) try { Mirar(); } catch (Exception) { } finally { Monitor.Exit(turno); } }, null, 0, 3000);
        }
        public void Dispose()
        {
            var r0 = reloj; reloj = null; if (r0 == null) return;
            using (var fin = new ManualResetEvent(false)) if (r0.Dispose(fin)) fin.WaitOne(5000);
            try { if (oyente != null) { oyente.Enabled = false; oyente.Dispose(); } } catch (Exception) { }
            try { arranques?.Stop(); arranques?.Dispose(); } catch (Exception) { }
            Restablecer(); lock (llave) { Unir(); Guardar(); }
        }
        // Deja el registro de Windows como estaba, incluso si el programa se cerró de golpe la vez anterior.
        public static void Restablecer()
        {
            using (var k = Registry.LocalMachine.OpenSubKey(Clave, true))
                if (k?.GetValue("RegistroDns") != null)
                    try { using (var c = new EventLogConfiguration(Registro)) { c.IsEnabled = false; c.SaveChanges(); } k.DeleteValue("RegistroDns"); } catch (Exception) { }
        }

        // De los que duraron un instante a veces solo se sabe el nombre: se juntan con el mismo .exe ya ubicado, si hay uno solo.
        void Unir()
        {
            foreach (var x in Vistos.Where(k => !k.Value.Ruta.Contains("\\")).ToList())
            {
                var igual = Vistos.Values.Where(v => v.Ruta.Contains("\\") && Path.GetFileName(v.Ruta).Equals(x.Value.Ruta, StringComparison.OrdinalIgnoreCase)).ToList();
                if (igual.Count != 1) continue;
                foreach (var s in x.Value.Sitios) { if (igual[0].Sitios.TryGetValue(s.Key, out var n)) { n.Veces += s.Value.Veces; n.Cortes += s.Value.Cortes; if (s.Value.Ultima > n.Ultima) n.Ultima = s.Value.Ultima; if (s.Value.Primera < n.Primera) n.Primera = s.Value.Primera; } else igual[0].Sitios[s.Key] = s.Value; }
                Vistos.Remove(x.Key);
            }
        }

        // Los que siguen sin ubicar se buscan una vez en las carpetas de lo instalado.
        readonly HashSet<string> buscados = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public void Ubicar(IEnumerable<string> carpetas)
        {
            List<string> faltan; lock (llave) { Unir(); faltan = Vistos.Values.Where(v => !v.Ruta.Contains("\\")).Select(v => v.Ruta).Where(buscados.Add).ToList(); }
            if (faltan.Count == 0) return;
            var lista = carpetas.Where(c => c.Length > 3 && Directory.Exists(c)).Concat(new[] { Environment.SystemDirectory }).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            foreach (var n in faltan)
            {
                var r = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var c in lista) try { foreach (var a in Directory.EnumerateFiles(c, n, c == Environment.SystemDirectory ? SearchOption.TopDirectoryOnly : SearchOption.AllDirectories)) r.Add(a); } catch (Exception) { }
                if (r.Count != 1) continue;
                lock (llave) foreach (var x in Vistos.Where(k => k.Value.Ruta.Equals(n, StringComparison.OrdinalIgnoreCase)).ToList()) { Vistos.Remove(x.Key); x.Value.Ruta = r.First(); Vistos[x.Value.Ruta + "|" + x.Value.Servicio] = x.Value; }
            }
        }

        void LeerServicios()
        {
            var g = new Dictionary<int, List<string>>();
            using (var s = new ManagementObjectSearcher("SELECT Name, ProcessId FROM Win32_Service WHERE ProcessId <> 0"))
                foreach (ManagementObject o in s.Get())
                { int p = Convert.ToInt32(o["ProcessId"]); if (!g.ContainsKey(p)) g[p] = new List<string>(); g[p].Add((string)o["Name"]); }
            lock (llave) foreach (var x in g) { x.Value.Sort(); servicios[x.Key] = string.Join(", ", x.Value); if (x.Value.Contains("Dnscache")) dnscache = x.Key; }
        }

        void Dns(EventRecord r)
        {
            int pid = r.ProcessId ?? 0; string d = (r.Properties[0].Value as string ?? "").TrimEnd('.').ToLowerInvariant();
            if (r.Properties.Count > 4 && r.Properties[4].Value is string res)
                lock (llave) foreach (var x in res.Split(';')) if (IPAddress.TryParse(x.Trim(), out var ip)) nombres[Ip(ip)] = d;
            if (pid == dnscache || !Lista.EsDominio(d) || d.EndsWith(".local") || d.EndsWith(".lan") || d.EndsWith(".arpa") || d.EndsWith(".home")) return;
            Anotar(pid, d);
        }
        static string Ip(IPAddress a) => (a.IsIPv4MappedToIPv6 ? a.MapToIPv4() : a).ToString();

        void Anotar(int pid, string sitio)
        {
            if (pid <= 4 || pid == yo) return;
            string ruta = Ruta(pid); if (ruta == null) { lock (llave) pendientes.Add((pid, sitio, DateTime.UtcNow)); return; }
            lock (llave)
            {
                string serv = "";
                if (Path.GetFileName(ruta).Equals("svchost.exe", StringComparison.OrdinalIgnoreCase)) servicios.TryGetValue(pid, out serv);
                string clave = ruta + "|" + serv;
                if (!Vistos.TryGetValue(clave, out var v)) Vistos[clave] = v = new Visto { Ruta = ruta, Servicio = serv ?? "" };
                if (!v.Sitios.TryGetValue(sitio, out var n)) v.Sitios[sitio] = n = new Dato();
                bool corte = Bloqueados.Contains(sitio); if (corte) n.Cortes++; else n.Veces++; n.Ultima = DateTime.Now; cambio = true;
                string prog = Path.GetFileName(ruta); var u = recientes.First?.Value;
                if (u == null || u.Programa != prog || u.Sitio != sitio || (DateTime.Now - u.Hora).TotalSeconds > 5) { recientes.AddFirst(new Reciente { Hora = DateTime.Now, Programa = prog, Sitio = sitio, Cortado = corte }); if (recientes.Count > 200) recientes.RemoveLast(); }
            }
        }

        void Mirar()
        {
            List<(int pid, string sitio, DateTime hora)> p2; lock (llave) { p2 = pendientes.Where(x => DateTime.UtcNow - x.hora < TimeSpan.FromSeconds(30)).ToList(); pendientes.Clear(); }
            foreach (var x in p2) if (Ruta(x.pid) != null) Anotar(x.pid, x.sitio); else lock (llave) pendientes.Add(x);
            // Con el aviso de arranques basta un repaso de vez en cuando; sin él, se mira en cada vuelta.
            if (Fallo != null || vuelta % 20 == 0) foreach (var p in Process.GetProcesses()) using (p) lock (llave) if (!rutas.ContainsKey(p.Id)) Ruta(p.Id);
            if (++vuelta % 40 == 0) LeerServicios();
            if (vuelta % 100 == 0) lock (llave) { if (cambio) Guardar(); cambio = false; if (nombres.Count > 20000) nombres.Clear(); if (conexiones.Count > 20000) conexiones.Clear(); if (rutas.Count > 20000) rutas.Clear(); }
            var abiertos = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            EnumWindows((h, _) => { if (IsWindowVisible(h) && GetWindowTextLength(h) > 0) { GetWindowThreadProcessId(h, out int pid); var r = Ruta(pid); if (r != null) abiertos.Add(r); } return true; }, IntPtr.Zero);
            lock (llave) foreach (var v in Vistos.Values) if (abiertos.Contains(v.Ruta)) v.Abierto = true;
            foreach (int familia in new[] { 2, 23 }) Tcp(familia);
        }

        void Tcp(int familia)
        {
            int tam = 0; GetExtendedTcpTable(IntPtr.Zero, ref tam, false, familia, 4, 0);
            var mem = Marshal.AllocHGlobal(tam += 8192);
            try
            {
                if (GetExtendedTcpTable(mem, ref tam, false, familia, 4, 0) != 0) return;
                int n = Marshal.ReadInt32(mem), largo = familia == 2 ? 24 : 56;
                for (int i = 0; i < n; i++)
                {
                    IntPtr f = mem + 4 + i * largo; IPAddress ip; int local, pid;
                    if (familia == 2) { ip = new IPAddress((uint)Marshal.ReadInt32(f, 12)); local = Marshal.ReadInt32(f, 8); pid = Marshal.ReadInt32(f, 20); }
                    else { var b = new byte[16]; Marshal.Copy(f + 24, b, 0, 16); ip = new IPAddress(b); local = Marshal.ReadInt32(f, 20); pid = Marshal.ReadInt32(f, 52); if (ip.IsIPv4MappedToIPv6) ip = ip.MapToIPv4(); }
                    if (!Publica(ip)) continue;
                    string t = ip.ToString(), nombre;
                    lock (llave) { if (!conexiones.Add(pid + ":" + local + ">" + t)) continue; if (nombres.TryGetValue(t, out nombre)) { string r = Ruta(pid); if (r != null && Vistos.Values.Any(v => v.Ruta == r && v.Sitios.ContainsKey(nombre))) continue; } }
                    Anotar(pid, nombre ?? t);
                }
            }
            finally { Marshal.FreeHGlobal(mem); }
        }
        static bool Publica(IPAddress a)
        {
            if (IPAddress.IsLoopback(a) || a.IsIPv6LinkLocal || a.IsIPv6Multicast) return false;
            var b = a.GetAddressBytes();
            if (b.Length == 16) return (b[0] & 0xFE) != 0xFC && b.Any(x => x != 0);
            return !(b[0] == 0 || b[0] == 10 || b[0] >= 224 || (b[0] == 172 && b[1] >= 16 && b[1] < 32) || (b[0] == 192 && b[1] == 168) || (b[0] == 169 && b[1] == 254));
        }
        string Ruta(int pid, string arranca = null)
        {
            lock (llave)
            {
                if (arranca != null)
                {
                    servicios.Remove(pid);
                    // El aviso puede llegar cuando ya terminó: si lo guardado es de otro programa, vale el nombre.
                    if (!rutas.TryGetValue(pid, out var r0) || !Path.GetFileName(r0).Equals(arranca, StringComparison.OrdinalIgnoreCase)) rutas[pid] = arranca;
                }
                var h = OpenProcess(0x1000, false, pid);
                if (h != IntPtr.Zero)
                    try { var s = new StringBuilder(1024); int l = s.Capacity; if (QueryFullProcessImageName(h, 0, s, ref l)) return rutas[pid] = s.ToString(); } finally { CloseHandle(h); }
                return rutas.TryGetValue(pid, out var r) ? r : null;    // ya terminó: usa lo que se vio antes
            }
        }

        void Cargar()
        {
            if (File.Exists(Archivo)) foreach (var l in File.ReadAllLines(Archivo))
                {
                    var c = l.Split('\t'); if (c.Length < 5 || !int.TryParse(c[4], out int n)) continue;
                    var d = new Dato { Veces = n }; if (c.Length == 8 && int.TryParse(c[5], out int co) && long.TryParse(c[6], out long p) && long.TryParse(c[7], out long u)) { d.Cortes = co; d.Primera = new DateTime(p); d.Ultima = new DateTime(u); } else d.Primera = d.Ultima = File.GetLastWriteTime(Archivo);
                    string clave = c[0] + "|" + c[1];
                    if (!Vistos.TryGetValue(clave, out var v)) Vistos[clave] = v = new Visto { Ruta = c[0], Servicio = c[1], Abierto = c[2] == "1" };
                    v.Sitios[c[3]] = d;
                }
        }
        void Guardar() => File.WriteAllLines(Archivo, Vistos.Values.SelectMany(v => v.Sitios.Select(s => string.Join("\t", v.Ruta, v.Servicio, v.Abierto ? "1" : "0", s.Key, s.Value.Veces, s.Value.Cortes, s.Value.Primera.Ticks, s.Value.Ultima.Ticks))));

        delegate bool Enumerar(IntPtr h, IntPtr l);
        [DllImport("user32.dll")] static extern bool EnumWindows(Enumerar f, IntPtr l);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern int GetWindowTextLength(IntPtr h);
        [DllImport("user32.dll")] static extern int GetWindowThreadProcessId(IntPtr h, out int pid);
        [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(int acceso, bool heredar, int pid);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool QueryFullProcessImageName(IntPtr h, int m, StringBuilder s, ref int l);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        [DllImport("iphlpapi.dll")] static extern int GetExtendedTcpTable(IntPtr t, ref int tam, bool orden, int familia, int clase, int r);
    }
}
