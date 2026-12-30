using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using Microsoft.Win32;

namespace TelemetriaCanopolis
{
    // Bloqueo de sitios sueltos con el archivo hosts, en un bloque propio. Nunca toca lo que ya había.
    static class Sitios
    {
        const string Clave = @"SOFTWARE\Canopolis\Telemetria\Sitios", Ini = "# Telemetria Canopolis: inicio", Fin = "# Telemetria Canopolis: fin";
        static readonly string Hosts = Path.Combine(Environment.SystemDirectory, @"drivers\etc\hosts");
        static readonly Encoding Latin = Encoding.GetEncoding(28591);   // conserva cada byte del archivo
        static readonly string[] Microsoft = { "microsoft.com", "windows.com", "windows.net", "windowsupdate.com", "live.com", "msn.com", "bing.com", "office.com", "office.net", "office365.com", "microsoftonline.com", "skype.com", "msedge.net", "azure.com", "azureedge.net", "akadns.net", "trafficmanager.net", "msocdn.com", "msauth.net", "msftauth.net", "xboxlive.com", "sharepoint.com", "visualstudio.com", "nsatc.net", "msecnd.net", "msftconnecttest.com", "msftncsi.com", "onedrive.com", "1drv.com", "cloudapp.net", "s-microsoft.com", "microsoft.us", "cortana.ai", "msads.net", "applicationinsights.io" };
        static readonly string[] Nunca = { "canopolis.info", "github.com", "githubusercontent.com", "kaspersky.com", "kaspersky-labs.com", "kaspersky.net", "ksn.kaspersky-labs.com", "localhost", "adobegenuine.com", "licenses.adobe.com", "genuine.adobe.com" };
        static bool De(string d, string[] l) => l.Any(x => d == x || d.EndsWith("." + x, StringComparison.OrdinalIgnoreCase));
        public static bool EsMicrosoft(string d) => De(d, Microsoft);
        public static string PorQueNo(string d) =>
            !Lista.EsDominio(d) ? "Es una dirección sin nombre; no se puede bloquear así." :
            EsMicrosoft(d) ? "Es de Microsoft; se corta con los ajustes de Windows, Edge u Office." :
            De(d, Nunca) || d.StartsWith("lcs-") && d.EndsWith(".adobe.io") ? "Es de licencias, de tu antivirus o de este programa; no se toca." : null;

        public static Dictionary<string, string> Bloqueados()
        {
            var r = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            using (var k = Registry.LocalMachine.OpenSubKey(Clave)) foreach (var n in k?.GetValueNames() ?? new string[0]) r[n] = k.GetValue(n) as string ?? "";
            var hay = new HashSet<string>(Leer().bloque, StringComparer.OrdinalIgnoreCase);
            return r.Where(x => hay.Contains(x.Key)).ToDictionary(x => x.Key, x => x.Value, StringComparer.OrdinalIgnoreCase);
        }
        // Los que este programa bloqueó y alguien borró del archivo hosts.
        public static List<string> Borrados()
        {
            var hay = new HashSet<string>(Leer().bloque, StringComparer.OrdinalIgnoreCase);
            using (var k = Registry.LocalMachine.OpenSubKey(Clave)) return (k?.GetValueNames() ?? new string[0]).Where(n => !hay.Contains(n)).ToList();
        }
        public static void Reponer() { var d = Borrados(); if (d.Count > 0) Escribir(Leer().bloque.Concat(d)); }
        public static void DesbloquearTodo() { using (var k = Registry.LocalMachine.OpenSubKey(Clave)) if (k == null) return; Desbloquear(Leer().bloque.Concat(Bloqueados().Keys).Concat(Borrados()).ToList()); }
        static (string antes, List<string> bloque, string despues) Leer()
        {
            string t = File.Exists(Hosts) ? File.ReadAllText(Hosts, Latin) : "";
            int a = t.IndexOf(Ini, StringComparison.Ordinal), b = a < 0 ? -1 : t.IndexOf(Fin, a, StringComparison.Ordinal);
            if (a < 0 || b < 0) return (t, new List<string>(), "");
            var dom = t.Substring(a, b - a).Split('\n').Select(l => l.Trim()).Where(l => l.StartsWith("0.0.0.0 ")).Select(l => l.Substring(8).Trim()).ToList();
            return (t.Substring(0, a), dom, t.Substring(b + Fin.Length).TrimStart('\r', '\n'));
        }
        static void Escribir(IEnumerable<string> dominios)
        {
            var (antes, _, despues) = Leer();
            var lista = dominios.Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(x => x).ToList();
            string copia = Path.Combine(Listas.Carpeta, "hosts.original");
            if (!File.Exists(copia) && File.Exists(Hosts)) File.WriteAllText(copia, antes + despues, Latin);
            if (lista.Count > 0 && antes.Length > 0 && !antes.EndsWith("\n")) antes += "\r\n";
            string t = antes + (lista.Count == 0 ? "" : Ini + "\r\n" + string.Join("", lista.Select(d => "0.0.0.0 " + d + "\r\n")) + Fin + "\r\n") + despues;
            var atr = File.Exists(Hosts) ? File.GetAttributes(Hosts) : FileAttributes.Normal;
            if ((atr & FileAttributes.ReadOnly) != 0) File.SetAttributes(Hosts, atr & ~FileAttributes.ReadOnly);
            try { File.WriteAllText(Hosts, t, Latin); } finally { if ((atr & FileAttributes.ReadOnly) != 0) File.SetAttributes(Hosts, atr); }
            if (File.ReadAllText(Hosts, Latin) != t) throw new IOException("Otro programa no dejó guardar el bloqueo (puede ser tu antivirus).");
            var p = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "ipconfig.exe"), "/flushdns") { UseShellExecute = false, CreateNoWindow = true });
            p.WaitForExit(10000);
        }
        public static void Bloquear(string programa, IEnumerable<string> dominios)
        {
            var d = dominios.Where(x => PorQueNo(x) == null).ToList();
            if (d.Count == 0) return;
            Escribir(Leer().bloque.Concat(d));
            using (var k = Registry.LocalMachine.CreateSubKey(Clave)) foreach (var x in d) k.SetValue(x, programa);
        }
        public static void Desbloquear(IEnumerable<string> dominios)
        {
            var d = new HashSet<string>(dominios, StringComparer.OrdinalIgnoreCase);
            Escribir(Leer().bloque.Where(x => !d.Contains(x)));
            using (var k = Registry.LocalMachine.CreateSubKey(Clave)) foreach (var x in d) k.DeleteValue(x, false);
        }
    }
}
