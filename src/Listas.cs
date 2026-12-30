using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace TelemetriaCanopolis
{
    class Hallazgo { public int Grupo; public string Lista, Categoria; }

    class Lista
    {
        public string Id, Nombre, Original, Formato; public int Grupo; public bool Sufijo;
        public string Estado = "Sin descargar"; public DateTime? Fecha;
        // El grupo 1 guarda el nombre y su categoría; el grupo 2 (cientos de miles) solo una huella de 8 bytes por sitio.
        Dictionary<string, string> sitios = new Dictionary<string, string>(); ulong[] huellas = new ulong[0];
        public int Cuantos => Grupo == 1 ? sitios.Count : huellas.Length;
        static ulong Huella(string d) { ulong h = 14695981039346656037UL; foreach (char c in d) { h ^= c; h *= 1099511628211UL; } return h; }
        string Archivo => Path.Combine(Listas.Carpeta, Id + ".txt");
        string Nuevo => Path.Combine(Listas.Carpeta, Id + ".nuevo");
        string Marca => Path.Combine(Listas.Carpeta, Id + ".etag");
        public string Url
        {
            get { using (var k = Registry.LocalMachine.OpenSubKey(Listas.Clave)) return k?.GetValue(Id) as string ?? Original; }
            set
            {
                using (var k = Registry.LocalMachine.CreateSubKey(Listas.Clave)) if (value == Original) k.DeleteValue(Id, false); else k.SetValue(Id, value);
                File.Delete(Marca);
            }
        }

        // Baja la lista solo si cambió. Si falla o viene vacía, conserva la última copia buena.
        public void Actualizar(bool forzar)
        {
            string fallo = null;
            if (forzar || !File.Exists(Archivo) || !File.Exists(Marca) || DateTime.UtcNow - File.GetLastWriteTimeUtc(Marca) > TimeSpan.FromHours(24))
                try
                {
                    var r = (HttpWebRequest)WebRequest.Create(Url);
                    r.UserAgent = "Telemetria-Canopolis"; r.Timeout = 20000; r.ReadWriteTimeout = 30000;
                    r.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
                    if (File.Exists(Archivo) && File.Exists(Marca)) { var e = File.ReadAllText(Marca).Trim(); if (e != "") r.Headers[HttpRequestHeader.IfNoneMatch] = e; }
                    try
                    {
                        using (var p = (HttpWebResponse)r.GetResponse())
                        {
                            using (var s = p.GetResponseStream()) using (var a = File.Create(Nuevo)) s.CopyTo(a);
                            if (!Leer(Nuevo).Any()) throw new InvalidDataException("la dirección ya no trae una lista");
                            File.Copy(Nuevo, Archivo, true); File.WriteAllText(Marca, p.Headers[HttpResponseHeader.ETag] ?? "");
                        }
                    }
                    catch (WebException w) when ((w.Response as HttpWebResponse)?.StatusCode == HttpStatusCode.NotModified) { File.SetLastWriteTimeUtc(Marca, DateTime.UtcNow); }
                }
                catch (Exception e) { fallo = e.Message; }
            try { File.Delete(Nuevo); } catch (IOException) { }
            if (File.Exists(Archivo) && (Cuantos == 0 || Fecha != File.GetLastWriteTime(Archivo)))
            {
                if (Grupo == 1) { var n = new Dictionary<string, string>(); foreach (var x in Leer(Archivo)) n[x.Key] = x.Value; sitios = n; }
                else huellas = Leer(Archivo).Select(x => Huella(x.Key)).Distinct().OrderBy(x => x).ToArray();
                Fecha = File.GetLastWriteTime(Archivo);
            }
            Estado = fallo == null ? "Al día" : Cuantos > 0 ? "No se pudo actualizar; uso la copia guardada" : "No se pudo descargar";
        }

        static readonly Regex Dominio = new Regex(@"^(?=.{4,253}$)([a-z0-9_]([a-z0-9_-]{0,61}[a-z0-9_])?\.)+[a-z][a-z0-9-]{1,61}$", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        public static bool EsDominio(string d) => Dominio.IsMatch(d);

        IEnumerable<KeyValuePair<string, string>> Leer(string archivo)
        {
            KeyValuePair<string, string>? r = null;
            void Poner(string d, string cat) { d = d.Trim().TrimEnd('.').ToLowerInvariant(); if (EsDominio(d)) r = new KeyValuePair<string, string>(d, cat); }
            string cat2 = ""; bool dentro = Formato != "ps1" && Formato != "psd1";
            foreach (var cruda in File.ReadLines(archivo))
            {
                r = null;
                string l = cruda.Trim();
                if (l == "" || l[0] == '#' || l[0] == '!') continue;
                switch (Formato)
                {
                    case "dominios": Poner(l.Split(' ', '\t', '#')[0], ""); break;
                    case "hosts": { var p = l.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries); if (p.Length > 1) Poner(p[1], ""); break; }
                    case "csv": { var p = l.Split(','); if (p.Length > 2 && p[1] == "safe") Poner(p[0], "NVIDIA"); break; }
                    case "ps1":
                        if (l.StartsWith("$TelemetryDomains")) { dentro = true; break; }
                        if (dentro && l == "}") { dentro = false; break; }
                        if (!dentro) break;
                        var c = Regex.Match(l, "^[\"']([^\"']+)[\"']\\s*=\\s*@\\(");
                        if (c.Success) { cat2 = c.Groups[1].Value; break; }
                        var m = Regex.Match(l, "^[\"']([^\"']+)[\"']");
                        if (m.Success) Poner(m.Groups[1].Value, cat2);
                        break;
                    case "psd1":
                        if (l.StartsWith("DomainsMinimal")) dentro = true;
                        else if (dentro && l == ")") dentro = false;
                        else if (dentro) Poner(l.Trim('\'', '"', ','), "Adobe");
                        break;
                }
                if (r != null) yield return r.Value;
            }
        }

        public Hallazgo Buscar(string d)
        {
            for (string x = d; x != null;)
            {
                string c = null; if (Grupo == 1 ? sitios.TryGetValue(x, out c) : Array.BinarySearch(huellas, Huella(x)) >= 0) return new Hallazgo { Grupo = Grupo, Lista = Nombre, Categoria = c };
                int p = Sufijo ? x.IndexOf('.') : -1;
                x = p > 0 && x.IndexOf('.', p + 1) > 0 ? x.Substring(p + 1) : null;
            }
            return null;
        }
    }

    static class Listas
    {
        public const string Clave = @"SOFTWARE\Canopolis\Telemetria\Listas";
        public static readonly string Carpeta = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Telemetria Canopolis");
        const string G = "https://raw.githubusercontent.com/";
        public static readonly Lista[] Todas =
        {
            new Lista { Id="block-telemetry", Nombre="Block-Telemetry", Grupo=1, Formato="ps1", Original=G+"NephVx2/Block-Telemetry/main/Block-Telemetry.ps1" },
            new Lista { Id="hagezi-microsoft", Nombre="HaGeZi Microsoft", Grupo=1, Formato="dominios", Sufijo=true, Original=G+"hagezi/dns-blocklists/main/wildcard/native.winoffice-onlydomains.txt" },
            new Lista { Id="adobe-telemetry", Nombre="Disable-AdobeTelemetry", Grupo=1, Formato="psd1", Original=G+"SysAdminDoc/Disable-AdobeTelemetry/main/Data/Inventories.psd1" },
            new Lista { Id="nvidia", Nombre="Nvidia telemetry block", Grupo=1, Formato="csv", Original=G+"upnorthmedia/nvidia-telemetry-block/main/data/domains.csv" },
            new Lista { Id="hagezi-pro", Nombre="HaGeZi Multi PRO", Grupo=2, Formato="dominios", Sufijo=true, Original=G+"hagezi/dns-blocklists/main/wildcard/pro-onlydomains.txt" },
            new Lista { Id="shadowwhisperer", Nombre="ShadowWhisperer Tracking", Grupo=2, Formato="dominios", Original=G+"ShadowWhisperer/BlockLists/master/Lists/Tracking" },
            new Lista { Id="a-dove", Nombre="a-dove-is-dumb (Adobe)", Grupo=2, Formato="hosts", Original=G+"ignaciocastro/a-dove-is-dumb/main/list.txt" },
        };
        public static void Preparar()
        {
            Directory.CreateDirectory(Carpeta);
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
        }
        public static Hallazgo Buscar(string d)
        {
            foreach (var l in Todas) { var h = l.Buscar(d); if (h != null) return h; }   // el grupo 1 va primero
            return null;
        }
    }
}
