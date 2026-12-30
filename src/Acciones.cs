using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.ServiceProcess;
using Microsoft.Win32;

namespace TelemetriaCanopolis
{
    // Cada acción sabe leer su estado, guardar cómo estaba, aplicarse y restaurarse.
    abstract class Accion
    {
        public string Clave;
        public virtual bool Existe => true;
        public abstract bool? Aplicada();      // null: no se puede leer sin permiso de administrador
        public abstract string Leer();         // estado actual, en texto, para el respaldo
        public abstract void Aplicar();
        public abstract void Restaurar(string antes);
    }

    class AccionRegistro : Accion
    {
        readonly bool usuario, soloSiExiste; readonly RegistryView vista; readonly string ruta, nombre; readonly int valor;
        public AccionRegistro(bool usuario, RegistryView vista, string ruta, string nombre, int valor, bool soloSiExiste = false)
        {
            this.usuario = usuario; this.vista = vista; this.ruta = ruta; this.nombre = nombre; this.valor = valor; this.soloSiExiste = soloSiExiste;
            Clave = (usuario ? "U" : "M") + (vista == RegistryView.Registry32 ? "32" : "64") + "|" + ruta.Replace('\\', '/') + "|" + nombre;
        }
        RegistryKey Base() => RegistryKey.OpenBaseKey(usuario ? RegistryHive.Users : RegistryHive.LocalMachine, vista);
        string Ruta => usuario ? Motor.Sid + "\\" + ruta : ruta;
        public override bool Existe
        {
            get { if (!soloSiExiste) return true; using (var b = Base()) using (var k = b.OpenSubKey(Ruta)) return k != null; }
        }
        public override bool? Aplicada()
        {
            using (var b = Base()) using (var k = b.OpenSubKey(Ruta)) return k?.GetValue(nombre) is int v && v == valor;
        }
        public override string Leer()
        {
            using (var b = Base()) using (var k = b.OpenSubKey(Ruta))
            {
                var v = k?.GetValue(nombre, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
                if (v == null) return "nada";
                var tipo = k.GetValueKind(nombre);
                if (v is int || v is string) return tipo + ":" + v;
                throw new InvalidOperationException("El ajuste " + nombre + " tiene un formato que no conozco; no lo toco.");
            }
        }
        public override void Aplicar()
        {
            using (var b = Base()) using (var k = b.CreateSubKey(Ruta)) k.SetValue(nombre, valor, RegistryValueKind.DWord);
        }
        public override void Restaurar(string antes)
        {
            using (var b = Base())
            {
                if (antes == "nada")
                {
                    bool vacia = false;
                    using (var k = b.OpenSubKey(Ruta, true)) if (k != null) { k.DeleteValue(nombre, false); vacia = k.ValueCount == 0 && k.SubKeyCount == 0; }
                    if (vacia) b.DeleteSubKey(Ruta, false);
                    return;
                }
                int p = antes.IndexOf(':');
                var tipo = (RegistryValueKind)Enum.Parse(typeof(RegistryValueKind), antes.Substring(0, p));
                var texto = antes.Substring(p + 1);
                using (var k = b.CreateSubKey(Ruta)) k.SetValue(nombre, tipo == RegistryValueKind.DWord ? (object)int.Parse(texto) : texto, tipo);
            }
        }
    }

    class AccionServicio : Accion
    {
        readonly string servicio;
        public AccionServicio(string s) { servicio = s; Clave = "S|" + s; }
        string Ruta => @"SYSTEM\CurrentControlSet\Services\" + servicio;
        int Inicio(string valor) { using (var k = Registry.LocalMachine.OpenSubKey(Ruta)) return k?.GetValue(valor) is int v ? v : -1; }
        public override bool Existe => Inicio("Start") >= 0;
        public static bool Corriendo(string s)
        {
            try { using (var c = new ServiceController(s)) return c.Status != ServiceControllerStatus.Stopped; } catch (InvalidOperationException) { return false; }
        }
        public override bool? Aplicada() => Inicio("Start") == 4 && !Corriendo(servicio);
        public override string Leer() => Inicio("Start") + "," + Math.Max(0, Inicio("DelayedAutostart")) + "," + (Corriendo(servicio) ? 1 : 0);
        void Sc(string inicio)
        {
            var p = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "sc.exe"), "config " + servicio + " start= " + inicio) { UseShellExecute = false, CreateNoWindow = true });
            p.WaitForExit();
            if (p.ExitCode != 0) throw new InvalidOperationException("Windows no dejó cambiar el servicio " + servicio + " (código " + p.ExitCode + ").");
        }
        public override void Aplicar()
        {
            Sc("disabled");
            using (var c = new ServiceController(servicio))
                if (c.Status != ServiceControllerStatus.Stopped)
                {
                    if (c.Status != ServiceControllerStatus.StopPending) c.Stop();
                    c.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(40));
                }
        }
        public override void Restaurar(string antes)
        {
            var a = antes.Split(',');
            Sc(a[0] == "2" ? (a[1] == "1" ? "delayed-auto" : "auto") : a[0] == "3" ? "demand" : "disabled");
            if (a[2] == "1" && !Corriendo(servicio)) using (var c = new ServiceController(servicio)) { c.Start(); c.WaitForStatus(ServiceControllerStatus.Running, TimeSpan.FromSeconds(40)); }
        }
    }

    class AccionTarea : Accion
    {
        readonly string carpeta, tarea;
        public AccionTarea(string carpeta, string tarea) { this.carpeta = carpeta; this.tarea = tarea; Clave = "T|" + tarea; }
        dynamic Abrir()
        {
            dynamic s = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service"));
            s.Connect();
            return s.GetFolder(carpeta).GetTask(tarea);
        }
        public override bool Existe { get { try { Abrir(); return true; } catch (FileNotFoundException) { return false; } catch (DirectoryNotFoundException) { return false; } catch (Exception) { return true; } } }
        public override bool? Aplicada() { try { return !(bool)Abrir().Enabled; } catch (Exception) { return null; } }
        public override string Leer() => (bool)Abrir().Enabled ? "1" : "0";
        public override void Aplicar() { Abrir().Enabled = false; }
        public override void Restaurar(string antes) { Abrir().Enabled = antes == "1"; }
    }
}
