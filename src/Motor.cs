using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Management;
using System.Security.Principal;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace TelemetriaCanopolis
{
    enum Estado { Activo, Bloqueado, Parcial, YaApagado }

    class Instalado { public string Nombre, Fabricante, Carpeta, Archivo; public Programa Conocido; public bool Antivirus; }
    
    static partial class Motor
    {
        const string Raiz = @"SOFTWARE\Canopolis\Telemetria";
        public static readonly string Sid = SidDeSesion();
        // El programa corre como administrador; los ajustes personales son los de quien tiene abierta la sesión.
        static string SidDeSesion()
        {
            try
            {
                using (var s = new ManagementObjectSearcher("SELECT UserName FROM Win32_ComputerSystem"))
                    foreach (ManagementObject o in s.Get()) if (o["UserName"] is string u) return new NTAccount(u).Translate(typeof(SecurityIdentifier)).Value;
            }
            catch (Exception) { }
            return WindowsIdentity.GetCurrent().User.Value;
        }
        public static string Antivirus;    // otro antivirus activo, si lo hay
        static RegistryKey HKLM() => RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);

        public static bool TieneRespaldo(string id) { using (var b = HKLM()) using (var k = b.OpenSubKey(Raiz + @"\Respaldo\" + id)) return k != null; }
        public static string Error(string id) { using (var b = HKLM()) using (var k = b.OpenSubKey(Raiz + @"\Errores")) return k?.GetValue(id) as string; }

        public static Estado Ver(Programa p)
        {
            if (p.Id == "defender" && Antivirus != null && !AccionServicio.Corriendo("WinDefend") && !TieneRespaldo(p.Id)) return Estado.YaApagado;
            var r = p.Acciones.Where(a => a.Existe).Select(a => a.Aplicada() ?? TieneRespaldo(p.Id)).ToList();
            return r.All(x => x) ? Estado.Bloqueado : TieneRespaldo(p.Id) ? Estado.Parcial : Estado.Activo;
        }

        // Un fallo en un programa no detiene los demás.
        public static int Ejecutar(bool aplicar, IEnumerable<Programa> programas)
        {
            int fallos = 0;
            BuscarAntivirus();
            using (var b = HKLM()) using (var errores = b.CreateSubKey(Raiz + @"\Errores"))
                foreach (var p in programas)
                {
                    var malos = new List<string>();
                    if (aplicar && p.Id == "defender" && Antivirus == null) malos.Add("No hay otro antivirus activo. Defender se queda como está.");
                    else
                    {
                        string ruta = Raiz + @"\Respaldo\" + p.Id;
                        foreach (var a in p.Acciones)
                            try
                            {
                                if (aplicar)
                                {
                                    if (!a.Existe || a.Aplicada() == true) continue;
                                    using (var k = b.CreateSubKey(ruta)) if (k.GetValue(a.Clave) == null) k.SetValue(a.Clave, a.Leer());
                                    a.Aplicar();
                                    if (a.Aplicada() != true) malos.Add("Windows no conservó el cambio.");
                                }
                                else
                                {
                                    string antes; using (var k = b.OpenSubKey(ruta)) antes = k?.GetValue(a.Clave) as string;
                                    if (antes == null) continue;
                                    a.Restaurar(antes);
                                    using (var k = b.OpenSubKey(ruta, true)) k.DeleteValue(a.Clave, false);
                                }
                            }
                            catch (Exception e) { malos.Add(e.Message); }
                        bool vacio = false;
                        using (var k = b.OpenSubKey(ruta)) vacio = k != null && k.ValueCount == 0;
                        if (vacio) b.DeleteSubKey(ruta, false);
                    }
                    // Marca lo que sí quedó bloqueado, para notar después si algo lo vuelve a encender.
                    using (var k = b.CreateSubKey(Raiz + @"\Logrado")) if (aplicar && malos.Count == 0) k.SetValue(p.Id, 1); else k.DeleteValue(p.Id, false);
                    if (malos.Count == 0) errores.DeleteValue(p.Id, false);
                    else { fallos++; errores.SetValue(p.Id, string.Join(" ", malos.Distinct())); }
                }
            return fallos;
        }

        public static List<Programa> Reactivados()
        {
            using (var b = HKLM()) using (var k = b.OpenSubKey(Raiz + @"\Logrado")) return Catalogo.Todos.Where(p => k?.GetValue(p.Id) != null && TieneRespaldo(p.Id) && Ver(p) == Estado.Parcial).ToList();
        }
        public static int DeshacerTodo()
        {
            int n = Ejecutar(false, Catalogo.Todos.Where(p => TieneRespaldo(p.Id)).ToList());
            try { TelemetriaCanopolis.Sitios.DesbloquearTodo(); } catch (Exception) { n++; }
            return n;
        }
        public static int Ajuste(string n, int normal) { using (var b = HKLM()) using (var k = b.OpenSubKey(Raiz + @"\Ajustes")) return k?.GetValue(n) is int v ? v : normal; }
        public static void Ajuste(string n, bool v) { using (var b = HKLM()) using (var k = b.CreateSubKey(Raiz + @"\Ajustes")) k.SetValue(n, v ? 1 : 0); }

        public static void BuscarAntivirus()
        {
            Antivirus = null;
            try
            {
                using (var s = new ManagementObjectSearcher(@"root\SecurityCenter2", "SELECT displayName, productState FROM AntiVirusProduct"))
                    foreach (ManagementObject o in s.Get())
                    {
                        string n = o["displayName"] as string ?? ""; uint e = Convert.ToUInt32(o["productState"]);
                        if ((e & 0xF000) == 0x1000 && n.IndexOf("Defender", StringComparison.OrdinalIgnoreCase) < 0) Antivirus = n;
                    }
            }
            catch (Exception) { }          // sin Centro de seguridad: se trata como "no hay otro antivirus"
        }

        public static List<Instalado> LeerInstalados()
        {
            var lista = new Dictionary<string, Instalado>(StringComparer.OrdinalIgnoreCase);
            const string U = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall";
            foreach (var (h, v) in new[] { (RegistryHive.LocalMachine, RegistryView.Registry64), (RegistryHive.LocalMachine, RegistryView.Registry32), (RegistryHive.CurrentUser, RegistryView.Registry64) })
                using (var b = RegistryKey.OpenBaseKey(h, v)) using (var u = b.OpenSubKey(U))
                    foreach (var sub in u?.GetSubKeyNames() ?? new string[0])
                        try
                        {
                            using (var k = u.OpenSubKey(sub))
                            {
                                string n = (k.GetValue("DisplayName") as string)?.Trim();
                                if (string.IsNullOrEmpty(n) || (k.GetValue("SystemComponent") is int s && s == 1) || k.GetValue("ParentKeyName") != null || lista.ContainsKey(n)) continue;
                                string icono = (k.GetValue("DisplayIcon") as string ?? "").Trim();
                                icono = Regex.Replace(icono, @",\s*-?\d+$", "").Trim('"');
                                bool exe = icono.EndsWith(".exe", StringComparison.OrdinalIgnoreCase);
                                string carpeta = (k.GetValue("InstallLocation") as string ?? "").Trim('"', ' ');
                                if (carpeta == "" && exe) try { carpeta = Path.GetDirectoryName(icono); } catch (ArgumentException) { }
                                lista[n] = new Instalado { Nombre = n, Fabricante = (k.GetValue("Publisher") as string ?? "").Trim(), Carpeta = carpeta, Archivo = exe ? Path.GetFileName(icono) : "",
                                    Conocido = Catalogo.Todos.FirstOrDefault(p => p.Patron != null && Regex.IsMatch(n, p.Patron, RegexOptions.IgnoreCase)) };
                            }
                        }
                        catch (Exception) { }  // una entrada dañada no detiene la revisión
            string marca = Antivirus?.Split(' ')[0];
            foreach (var i in lista.Values) i.Antivirus = i.Conocido == null && !string.IsNullOrEmpty(marca) && i.Nombre.IndexOf(marca, StringComparison.OrdinalIgnoreCase) >= 0;
            return lista.Values.OrderBy(i => i.Nombre, StringComparer.CurrentCultureIgnoreCase).ToList();
        }

        public static string CarpetaDe(Programa p)
        {
            foreach (var exe in (p.Exe ?? "").Split(';'))
                foreach (var h in new[] { RegistryHive.LocalMachine, RegistryHive.CurrentUser })
                    foreach (var v in new[] { RegistryView.Registry64, RegistryView.Registry32 })
                        using (var b = RegistryKey.OpenBaseKey(h, v)) using (var k = b.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\" + exe))
                        {
                            string r = (k?.GetValue("") as string ?? "").Trim('"');
                            if (exe != "" && File.Exists(r)) return r;
                        }
            return null;
        }

    }
}
