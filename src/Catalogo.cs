using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Win32;

namespace TelemetriaCanopolis
{
    enum Consejo { Bloquear, Opcional, Riesgo }

    class Programa
    {
        public string Id, Nombre, Fabricante, Hace, Archivo, Nota, Pierdes, Como, Hecho, Fuente, Aviso;
        public string Patron;              // expresión que reconoce el nombre instalado
        public string Exe;                 // ejecutable principal, para ubicar la carpeta
        public Consejo Consejo;
        public Func<bool> Presente;        // para lo que viene con Windows
        public Accion[] Acciones;
    }

    static class Catalogo
    {
        const RegistryView V64 = RegistryView.Registry64, V32 = RegistryView.Registry32;
        static Accion M(string ruta, string nombre, int v, RegistryView vista = V64) => new AccionRegistro(false, vista, ruta, nombre, v);
        const string ChromeId = "{8A69D345-D564-463C-AFF1-A69D9E530F96}";
        public static readonly Programa[] Todos =
        {
            new Programa { Id="adobe", Nombre="Adobe Acrobat / Reader", Fabricante="Adobe", Patron="^Adobe (Acrobat|Reader)", Exe="Acrobat.exe;AcroRd32.exe", Consejo=Consejo.Bloquear,
                Hace="Envía a Adobe estadísticas de cómo usas el programa.", Archivo="LogTransport2.exe", Nota="No se borra; se apaga el envío",
                Pierdes="Los PDF abren igual.", Como="Con el ajuste del propio Adobe. No se borra ningún archivo.", Hecho="Ajuste de Adobe apagado", Fuente="Documentación de Adobe (bUsageMeasurement)",
                Acciones=new[]{ M(@"SOFTWARE\Policies\Adobe\Acrobat Reader\DC\FeatureLockDown","bUsageMeasurement",0), M(@"SOFTWARE\Policies\Adobe\Acrobat Reader\DC\FeatureLockDown","bUsageMeasurement",0,V32),
                                M(@"SOFTWARE\Policies\Adobe\Adobe Acrobat\DC\FeatureLockDown","bUsageMeasurement",0), M(@"SOFTWARE\Policies\Adobe\Adobe Acrobat\DC\FeatureLockDown","bUsageMeasurement",0,V32) } },
            new Programa { Id="firefox", Nombre="Mozilla Firefox", Fabricante="Mozilla", Patron="^Mozilla Firefox", Exe="firefox.exe", Consejo=Consejo.Bloquear,
                Hace="Envía a Mozilla datos técnicos y de uso.", Archivo="firefox.exe", Nota="Solo se apaga el envío; el navegador sigue",
                Pierdes="Navegas igual. Dirá que lo administra una organización.", Como="Con el ajuste del propio Firefox. Se aplica al volver a abrirlo.", Hecho="Envío de datos apagado; vuelve a abrir Firefox", Fuente="Documentación de Mozilla (DisableTelemetry)",
                Acciones=new[]{ M(@"SOFTWARE\Policies\Mozilla\Firefox","DisableTelemetry",1) } },
            new Programa { Id="chrome", Nombre="Google Chrome", Fabricante="Google", Patron="^Google Chrome$", Exe="chrome.exe", Consejo=Consejo.Bloquear,
                Hace="Envía a Google estadísticas de uso e informes de fallos.", Archivo="chrome.exe", Nota="Solo se apaga el envío; el navegador sigue",
                Pierdes="Navegas igual. Dirá que lo administra una organización.", Como="Con el ajuste del propio Chrome. Se aplica al volver a abrirlo. En una PC que no es de empresa, confírmalo en Configuración de Chrome.", Hecho="Ajuste apagado; vuelve a abrir Chrome", Fuente="Documentación de Google (MetricsReportingEnabled)",
                Acciones=new Accion[]{ M(@"SOFTWARE\Policies\Google\Chrome","MetricsReportingEnabled",0),
                    new AccionRegistro(false,V32,@"SOFTWARE\Google\Update\ClientStateMedium\"+ChromeId,"usagestats",0,true),
                    new AccionRegistro(true,V64,@"Software\Google\Update\ClientState\"+ChromeId,"usagestats",0,true) } },
            new Programa { Id="edge", Nombre="Microsoft Edge", Fabricante="Microsoft", Patron="^Microsoft Edge$", Exe="msedge.exe", Consejo=Consejo.Bloquear,
                Hace="Envía a Microsoft datos de uso; pueden incluir los sitios que visitas.", Archivo="msedge.exe", Nota="Solo se apaga el envío; el navegador sigue",
                Pierdes="Navegas igual. Dirá que lo administra una organización.", Como="Con el ajuste del propio Edge (versión 122 o posterior). Se aplica al volver a abrirlo.", Hecho="Envío de datos apagado; vuelve a abrir Edge", Fuente="Documentación de Microsoft (DiagnosticData)",
                Acciones=new[]{ M(@"SOFTWARE\Policies\Microsoft\Edge","DiagnosticData",0) } },
            new Programa { Id="office", Nombre="Microsoft Office", Fabricante="Microsoft", Patron="^(Microsoft 365|Microsoft Office)", Exe="WINWORD.EXE;EXCEL.EXE", Consejo=Consejo.Bloquear,
                Hace="Envía a Microsoft datos de diagnóstico de Word, Excel y los demás.", Archivo="WINWORD.EXE, EXCEL.EXE", Nota="Solo se baja el envío; Office sigue",
                Pierdes="Office sigue igual. Queda un envío mínimo.", Como="Con el ajuste de privacidad de Office. Funciona en Microsoft 365 y versiones recientes.", Hecho="Datos de diagnóstico apagados", Fuente="Documentación de Microsoft (sendtelemetry)",
                Acciones=new Accion[]{ new AccionRegistro(true,V64,@"Software\Policies\Microsoft\office\common\clienttelemetry","sendtelemetry",3) } },
            new Programa { Id="windows", Nombre="Telemetría de Windows", Fabricante="Microsoft", Presente=()=>true, Consejo=Consejo.Bloquear,
                Hace="Envía a Microsoft datos del equipo y de sus programas.", Archivo="CompatTelRunner.exe", Nota="Y el servicio DiagTrack",
                Pierdes="Windows sigue funcionando. Queda un mínimo según tu edición.", Como="Se detiene el servicio DiagTrack, se apagan sus tareas programadas y se pone el nivel más bajo que permita tu edición.", Hecho="Servicio DiagTrack detenido", Fuente="Documentación de Microsoft (AllowTelemetry)",
                Acciones=new Accion[]{ M(@"SOFTWARE\Policies\Microsoft\Windows\DataCollection","AllowTelemetry",0), new AccionServicio("DiagTrack"),
                    new AccionTarea(@"\Microsoft\Windows\Application Experience","Microsoft Compatibility Appraiser"),
                    new AccionTarea(@"\Microsoft\Windows\Application Experience","ProgramDataUpdater"),
                    new AccionTarea(@"\Microsoft\Windows\Customer Experience Improvement Program","Consolidator") } },
            new Programa { Id="errores", Nombre="Informe de errores", Fabricante="Microsoft", Presente=()=>true, Consejo=Consejo.Opcional,
                Hace="Envía un informe cuando un programa se cierra solo.", Archivo="WerFault.exe", Nota="Y el servicio WerSvc",
                Pierdes="Pierdes esos informes.", Como="Se apaga el informe de errores y su servicio.", Hecho="Informes apagados", Fuente="Documentación de Microsoft (Windows Error Reporting)",
                Acciones=new Accion[]{ M(@"SOFTWARE\Policies\Microsoft\Windows\Windows Error Reporting","Disabled",1), new AccionServicio("WerSvc") } },
            new Programa { Id="update", Nombre="Windows Update", Fabricante="Microsoft", Presente=()=>true, Consejo=Consejo.Riesgo,
                Hace="Busca y baja actualizaciones de Windows.", Archivo="wuauserv", Nota="Servicio; corre dentro de svchost.exe",
                Pierdes="Quedas sin parches y la Tienda puede fallar.", Como="Se detiene el servicio wuauserv y se apagan las actualizaciones automáticas. Windows puede volver a encenderlo.", Hecho="Servicio wuauserv detenido", Fuente="Documentación de Microsoft (NoAutoUpdate)",
                Aviso="No recibirás parches de seguridad; un antivirus no los reemplaza. La Tienda de Microsoft puede dejar de instalar aplicaciones. Windows puede volver a encenderlo solo.",
                Acciones=new Accion[]{ M(@"SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate\AU","NoAutoUpdate",1), new AccionServicio("wuauserv") } },
            new Programa { Id="defender", Nombre="Microsoft Defender", Fabricante="Microsoft", Presente=()=>new AccionServicio("WinDefend").Existe, Consejo=Consejo.Riesgo,
                Hace="Antivirus de Windows; consulta archivos con Microsoft.", Archivo="MsMpEng.exe", Nota="Y el servicio WinDefend",
                Pierdes="Necesita otro antivirus activo.", Como="Se apaga el envío de archivos y consultas a Microsoft. El antivirus en sí lo apaga Windows cuando hay otro antivirus activo.", Hecho="Envío a Microsoft apagado", Fuente="Documentación de Microsoft (SpynetReporting)",
                Aviso="Tu otro antivirus debe estar siempre activo. Si vence o lo quitas, revisa que Defender esté encendido.",
                Acciones=new Accion[]{ M(@"SOFTWARE\Policies\Microsoft\Windows Defender\Spynet","SpynetReporting",0), M(@"SOFTWARE\Policies\Microsoft\Windows Defender\Spynet","SubmitSamplesConsent",2) } },
        };
        public static Programa Buscar(string id) => Todos.FirstOrDefault(p => p.Id == id);
    }
}
