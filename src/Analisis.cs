using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Microsoft.Win32;
using Bloqueo = TelemetriaCanopolis.Sitios;

namespace TelemetriaCanopolis
{
    class Sitio { public string Dominio, Lista, Categoria, PorQueNo; public int Veces, Cortes, Grupo; public DateTime Ultima; public bool Marcado, Bloqueado; }
    class Fila
    {
        public Programa P; public Estado Estado; public string Nombre, Fabricante, Hace, Nota, Pierdes, Ruta, Archivo, Consejo = "Normal", Error;
        public bool Marcado, ConRespaldo, Sospechoso; public List<Sitio> Lugares = new List<Sitio>();
        public bool PuedeBloquear => P != null ? !(P.Id == "defender" && Motor.Antivirus == null) : Lugares.Any(s => s.PorQueNo == null && !s.Bloqueado);
        public int Cortes => Lugares.Sum(s => s.Cortes);
        public bool Visto => Lugares.Any(s => s.Ultima > DateTime.MinValue && (P == null || s.Grupo > 0));
        public string Cuando => Visto ? "Visto en tu PC: " + Lugares.Where(s => P == null || s.Grupo > 0).Max(s => s.Ultima).ToString("dd/MM/yyyy HH:mm") : P != null ? "No visto aún; es lo que dice su fabricante" : "";
        public bool ConTelemetria => P != null || Lugares.Any(s => s.Grupo > 0);
    }

    static partial class Motor
    {
        // En un navegador, los sitios que visitas no son telemetría suya: solo cuentan los de su propio fabricante.
        static readonly Dictionary<string, string[]> Navegadores = new Dictionary<string, string[]>
        {
            { "firefox.exe", new[] { "mozilla.org", "mozilla.com", "mozilla.net", "firefox.com" } }, { "chrome.exe", new[] { "clients2.google.com", "clients4.google.com" } },
            { "msedge.exe", new[] { "microsoft.com", "msn.com", "msedge.net" } }, { "brave.exe", new[] { "brave.com" } }, { "opera.exe", new[] { "opera.com" } },
            { "vivaldi.exe", new[] { "vivaldi.com" } }, { "iexplore.exe", new string[0] }
        };
        static string Dueno(Visto v)
        {
            string e = Path.GetFileName(v.Ruta).ToLowerInvariant(), r = v.Ruta.ToLowerInvariant(), win = Environment.GetFolderPath(Environment.SpecialFolder.Windows).ToLowerInvariant();
            if (e == "chrome.exe") return "chrome";
            if (e == "firefox.exe") return "firefox";
            if (e == "msedge.exe") return "edge";
            if (r.Contains(@"\adobe\")) return "adobe";
            if (r.Contains(@"\microsoft office\")) return "office";
            if (r.Contains(@"\windows defender\")) return "defender";
            if (e == "werfault.exe" || e == "wermgr.exe" || v.Servicio.Contains("WerSvc")) return "errores";
            if (v.Servicio.Contains("wuauserv") || v.Servicio.Contains("UsoSvc") || e == "mousocoreworker.exe" || e == "usoclient.exe") return "update";
            return r.StartsWith(win + @"\") ? "windows" : null;
        }
        static readonly System.Collections.Concurrent.ConcurrentDictionary<string, (string, string)> fichas = new System.Collections.Concurrent.ConcurrentDictionary<string, (string, string)>();
        static string Cuantos(int n) => n == 1 ? "1 sitio" : n + " sitios";

        public static List<Fila> Revisar(List<Instalado> instalados, IEnumerable<Visto> vistos)
        {
            var filas = new List<Fila>(); var bloqueados = Bloqueo.Bloqueados();
            foreach (var p in Catalogo.Todos)
            {
                string exe = CarpetaDe(p);
                bool esta = p.Presente != null ? p.Presente() : instalados.Any(i => i.Conocido == p) || (p.Id == "edge" && exe != null);
                if (!esta && !TieneRespaldo(p.Id)) continue;
                var f = new Fila { P = p, Nombre = p.Nombre, Fabricante = p.Fabricante, Hace = p.Hace, Nota = p.Nota, Pierdes = p.Pierdes, Archivo = p.Archivo, Ruta = exe == null ? null : Path.GetDirectoryName(exe),
                    Consejo = p.Consejo == Consejo.Bloquear ? "Bloquear" : p.Consejo == Consejo.Opcional ? "Opcional" : "Con riesgo" };
                if (p.Id == "adobe" && f.Ruta != null && !File.Exists(Path.Combine(f.Ruta, p.Archivo))) f.Archivo = Path.GetFileName(exe);
                if (p.Id == "windows" || p.Id == "errores") f.Ruta = Environment.SystemDirectory;
                if (p.Id == "update") f.Ruta = Path.Combine(Environment.SystemDirectory, "svchost.exe");
                if (p.Id == "defender") using (var k = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\WinDefend"))
                    { string r = (k?.GetValue("ImagePath") as string ?? "").Trim('"'); if (r.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) f.Ruta = Path.GetDirectoryName(r); }
                filas.Add(f);
            }
            string marca = Antivirus?.Split(' ')[0];
            foreach (var v in vistos)
            {
                if (!string.IsNullOrEmpty(marca) && v.Ruta.IndexOf(marca, StringComparison.OrdinalIgnoreCase) >= 0) continue;   // el antivirus no se toca
                string dueno = Dueno(v), exe = Path.GetFileName(v.Ruta), min = exe.ToLowerInvariant();
                bool nav = Navegadores.TryGetValue(min, out var suyos);
                var f = filas.FirstOrDefault(x => dueno != null && x.P?.Id == dueno) ?? filas.FirstOrDefault(x => x.P == null && string.Equals(x.Ruta, v.Ruta, StringComparison.OrdinalIgnoreCase));
                if (f == null)
                {
                    string nombre = "", fab = "";
                    if (!fichas.TryGetValue(v.Ruta, out var fi)) { try { var i = FileVersionInfo.GetVersionInfo(v.Ruta); fi = ((string.IsNullOrWhiteSpace(i.FileDescription) ? i.ProductName : i.FileDescription) ?? "", i.CompanyName ?? ""); } catch (Exception) { fi = ("", ""); } fichas[v.Ruta] = fi; }
                    nombre = fi.Item1; fab = fi.Item2;
                    nombre = nombre.Trim() == "" ? exe : nombre.Trim();
                    if (filas.Any(x => x.Nombre == nombre)) nombre += " (" + exe + ")";
                    f = new Fila { Nombre = nombre, Fabricante = fab.Trim(), Archivo = exe, Ruta = v.Ruta, Sospechoso = !v.Abierto && !nav };
                    filas.Add(f);
                }
                foreach (var s in v.Sitios)
                {
                    if (nav && !suyos.Any(x => s.Key == x || s.Key.EndsWith("." + x))) continue;
                    var h = Listas.Buscar(s.Key);
                    if (f.P != null && h == null) continue;
                    var ya = f.Lugares.FirstOrDefault(x => x.Dominio == s.Key);
                    if (ya != null) { ya.Veces += s.Value.Veces; ya.Cortes += s.Value.Cortes; if (s.Value.Ultima > ya.Ultima) ya.Ultima = s.Value.Ultima; continue; }
                    string no = f.P != null && f.P.Id != "adobe" ? "Lo corta el ajuste de este programa." : Bloqueo.PorQueNo(s.Key);
                    f.Lugares.Add(new Sitio { Dominio = s.Key, Veces = s.Value.Veces, Cortes = s.Value.Cortes, Ultima = s.Value.Ultima, Grupo = h?.Grupo ?? 0, Lista = h?.Lista, Categoria = h?.Categoria, PorQueNo = no, Marcado = h?.Grupo == 1 && no == null });
                }
            }
            // Lo ya bloqueado sigue a la vista aunque ese programa no se haya conectado hoy.
            foreach (var g in bloqueados.GroupBy(b => b.Value))
            {
                var f = filas.FirstOrDefault(x => x.Nombre == g.Key);
                if (f == null) filas.Add(f = new Fila { Nombre = g.Key, Fabricante = "", Archivo = "" });
                foreach (var b in g)
                {
                    var s = f.Lugares.FirstOrDefault(x => x.Dominio == b.Key);
                    if (s == null) { var h = Listas.Buscar(b.Key); f.Lugares.Add(s = new Sitio { Dominio = b.Key, Grupo = h?.Grupo ?? 0, Lista = h?.Lista }); }
                    s.Marcado = true;
                }
            }
            foreach (var f in filas)
            {
                f.Lugares = f.Lugares.OrderBy(s => s.Grupo == 0 ? 3 : s.Grupo).ThenByDescending(s => s.Veces).ToList();
                Actualizar(f);
                if (f.P != null) { f.Marcado = f.P.Consejo == Consejo.Bloquear && f.Estado != Estado.Bloqueado && f.PuedeBloquear; continue; }
                int g1 = f.Lugares.Count(s => s.Grupo == 1), g2 = f.Lugares.Count(s => s.Grupo == 2); bool sinNombre = f.Lugares.Count > 0 && f.Lugares.All(s => !Lista.EsDominio(s.Dominio));
                f.Nota = "Se cortan sus sitios, no el programa";
                f.Sospechoso &= g1 + g2 == 0 && f.Lugares.Count > 0;
                if (g1 > 0) { f.Consejo = "Bloquear"; f.Hace = "Envía telemetría: se conectó a " + Cuantos(g1) + " de telemetría."; f.Pierdes = "Algo suyo podría fallar; se puede deshacer."; }
                else if (g2 > 0) { f.Consejo = "Opcional"; f.Hace = "Posible telemetría: se conectó a " + Cuantos(g2) + " de rastreo o publicidad."; f.Pierdes = "Algo podría fallar; tú decides."; }
                else if (f.Sospechoso && sinNombre) { f.Consejo = "Tú decides"; f.Hace = "Se conectó sin una ventana abierta, a direcciones sin nombre. Puede usar su propio DNS."; f.Pierdes = ""; }
                else if (f.Sospechoso) { f.Consejo = "Tú decides"; f.Hace = "Se conectó sin una ventana abierta, a " + Cuantos(f.Lugares.Count) + " fuera de las listas."; f.Pierdes = "Puede ser normal, como buscar una actualización."; }
                if (!f.PuedeBloquear && f.Estado == Estado.Activo) f.Pierdes = "Sus sitios no se pueden bloquear; mira el detalle.";
                f.Marcado = f.Estado != Estado.Bloqueado && f.Lugares.Any(s => s.Marcado && !s.Bloqueado);
            }
            return filas.OrderBy(f => f.PuedeBloquear || f.ConRespaldo ? 0 : 1).ToList();
        }

        public static void Actualizar(Fila f)
        {
            var b = Bloqueo.Bloqueados(); foreach (var s in f.Lugares) s.Bloqueado = b.ContainsKey(s.Dominio);
            bool alguno = f.Lugares.Any(s => s.Bloqueado), falta = f.Lugares.Any(s => s.Marcado && !s.Bloqueado);
            if (f.P != null)
            {
                f.Estado = Ver(f.P); f.ConRespaldo = TieneRespaldo(f.P.Id) || alguno; f.Error = Error(f.P.Id);
                if (f.Estado == Estado.Bloqueado && falta) f.Estado = Estado.Parcial;
                return;
            }
            f.ConRespaldo = alguno; f.Error = null;
            f.Estado = !alguno ? Estado.Activo : falta ? Estado.Parcial : Estado.Bloqueado;
        }
        // Aplica lo marcado y comprueba el resultado leyendo otra vez el estado.
        public static void Aplicar(Fila f)
        {
            string fallo = null;
            if (f.P != null) Ejecutar(true, new[] { f.P });
            try { Bloqueo.Bloquear(f.Nombre, f.Lugares.Where(s => s.Marcado && s.PorQueNo == null).Select(s => s.Dominio)); } catch (Exception e) { fallo = e.Message; }
            Actualizar(f); if (fallo != null) f.Error = fallo;
        }
        public static void Deshacer(Fila f)
        {
            string fallo = null;
            if (f.P != null) Ejecutar(false, new[] { f.P });
            try { var d = f.Lugares.Where(s => s.Bloqueado).Select(s => s.Dominio).ToList(); if (d.Count > 0) Bloqueo.Desbloquear(d); } catch (Exception e) { fallo = e.Message; }
            Actualizar(f); if (fallo != null) f.Error = fallo;
        }
    }
}
