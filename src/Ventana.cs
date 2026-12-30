using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shell;

namespace TelemetriaCanopolis
{
    class Ventana : Window
    {
        static Brush B(string c) { var b = (Brush)new BrushConverter().ConvertFromString(c); b.Freeze(); return b; }
        static readonly Brush Naranja = B("#ff5722"), Fuerte = B("#d84315"), Texto = B("#2d3436"), Gris = B("#5c6568"), Linea = B("#e6e8ea"), Rojo = B("#b3261e"), Verde = B("#2e6b34"), Ambar = B("#8a5a00");
        const string Estilos = @"<ResourceDictionary xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>
<Style x:Key='Boton' TargetType='Button'><Setter Property='Foreground' Value='#d84315'/><Setter Property='Background' Value='White'/><Setter Property='FontWeight' Value='Bold'/><Setter Property='Padding' Value='16,9'/><Setter Property='Cursor' Value='Hand'/><Setter Property='Margin' Value='10,0,0,0'/>
<Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Button'><Border x:Name='m' Background='{TemplateBinding Background}' BorderBrush='#d84315' BorderThickness='2' CornerRadius='6' Padding='{TemplateBinding Padding}'><ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/></Border>
<ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='m' Property='Opacity' Value='0.85'/></Trigger><Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='m' Property='BorderBrush' Value='#2d3436'/></Trigger><Trigger Property='IsEnabled' Value='False'><Setter TargetName='m' Property='Opacity' Value='0.4'/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>
<Style x:Key='Plano' TargetType='Button'><Setter Property='Background' Value='Transparent'/><Setter Property='Cursor' Value='Hand'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Button'><Border x:Name='m' Background='{TemplateBinding Background}' Padding='{TemplateBinding Padding}'><ContentPresenter HorizontalAlignment='{TemplateBinding HorizontalContentAlignment}' VerticalAlignment='Center'/></Border>
<ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='m' Property='Opacity' Value='0.7'/></Trigger><Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='m' Property='BorderBrush' Value='#2d3436'/><Setter TargetName='m' Property='BorderThickness' Value='1'/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>
<Style x:Key='Interruptor' TargetType='CheckBox'><Setter Property='Cursor' Value='Hand'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='CheckBox'><Border x:Name='f' Width='50' Height='26' CornerRadius='13' Background='#9aa1a4' BorderThickness='0' BorderBrush='#2d3436'><Ellipse x:Name='b' Width='20' Height='20' Fill='White' HorizontalAlignment='Left' Margin='3,0'/></Border>
<ControlTemplate.Triggers><Trigger Property='IsChecked' Value='True'><Setter TargetName='f' Property='Background' Value='#ff5722'/><Setter TargetName='b' Property='HorizontalAlignment' Value='Right'/></Trigger><Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='f' Property='BorderThickness' Value='2'/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>
</ResourceDictionary>";
        static readonly ResourceDictionary R = (ResourceDictionary)XamlReader.Parse(Estilos);

        internal static int Minutos = 10;
        internal List<Fila> filas = new List<Fila>(); internal List<Instalado> instalados = new List<Instalado>(); internal string aviso;
        internal readonly Grid cuerpo = new Grid(); int vista; CancellationTokenSource corte;

        public Ventana()
        {
            Title = "Telemetría Canópolis"; FontFamily = new FontFamily("Verdana"); FontSize = 13; Foreground = Texto; Background = Brushes.White;
            Icon = BitmapFrame.Create(new Uri("pack://application:,,,/icono.ico"));
            Width = Math.Min(1180, SystemParameters.WorkArea.Width); Height = Math.Min(760, SystemParameters.WorkArea.Height); MinWidth = 960; MinHeight = 520;
            WindowStartupLocation = WindowStartupLocation.CenterScreen; WindowStyle = WindowStyle.None; UseLayoutRounding = true;
            WindowChrome.SetWindowChrome(this, new WindowChrome { CaptionHeight = 58, ResizeBorderThickness = new Thickness(6), GlassFrameThickness = new Thickness(0, 0, 0, 1), CornerRadius = new CornerRadius(0) });
            var todo = new DockPanel(); var barra = new DockPanel { Background = Naranja, Height = 58, LastChildFill = false };
            var img = new Image { Source = new BitmapImage(new Uri("pack://application:,,,/icono.png")), Width = 36, Height = 36, Margin = new Thickness(16, 0, 12, 0) }; RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
            barra.Children.Add(img); barra.Children.Add(new TextBlock { Text = Title, Foreground = Brushes.White, FontSize = 19, FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center });
            void Mando(string s, string dice, Action a)
            {
                var b = new Button { Content = new TextBlock { Text = s, FontFamily = new FontFamily("Segoe MDL2 Assets"), Foreground = Brushes.White, FontSize = 12 }, Style = (Style)R["Plano"], Width = 46, ToolTip = dice };
                System.Windows.Automation.AutomationProperties.SetName(b, dice); WindowChrome.SetIsHitTestVisibleInChrome(b, true); DockPanel.SetDock(b, Dock.Right); b.Click += (o, e) => a(); barra.Children.Add(b);
            }
            Mando("\uE8BB", "Cerrar", Close); Mando("\uE922", "Agrandar", () => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized); Mando("\uE921", "Minimizar", () => WindowState = WindowState.Minimized);
            DockPanel.SetDock(barra, Dock.Top); todo.Children.Add(barra); todo.Children.Add(cuerpo);
            var marco = new Border { Child = todo, Background = Brushes.White, BorderBrush = Naranja, BorderThickness = new Thickness(1) }; Content = marco;
            StateChanged += (s, e) => marco.Padding = new Thickness(WindowState == WindowState.Maximized ? 7 : 0);
            Loaded += async (s, e) => { if (Minutos > 0) await Vigilar(); };
            Closing += (s, e) => corte?.Cancel();
        }

        // ---------- piezas ----------
        static TextBlock T(string t, Brush c = null, bool negrita = false, double tam = 13) => new TextBlock { Text = t ?? "", Foreground = c ?? Texto, FontWeight = negrita ? FontWeights.Bold : FontWeights.Normal, FontSize = tam, TextWrapping = TextWrapping.Wrap };
        static StackPanel Pila(params UIElement[] e) { var p = new StackPanel { VerticalAlignment = VerticalAlignment.Center }; foreach (var x in e) if (x != null) p.Children.Add(x); return p; }
        static TextBlock Chico(string t, Brush c = null) { var b = T(t, c ?? Gris, false, 11.5); b.Margin = new Thickness(0, 3, 0, 0); return b; }
        internal static Button Boton(string t, Action a, bool lleno = false)
        {
            var b = new Button { Content = t, Style = (Style)R["Boton"] }; if (lleno) { b.Background = Fuerte; b.Foreground = Brushes.White; }
            b.Click += (s, e) => a(); return b;
        }
        static Border Etiqueta(string t)
        {
            var (c, f) = t == "Opcional" || t == "Tú decides" ? (Ambar, "#fff6dc") : t == "Con riesgo" ? (Rojo, "#fdecea") : t == "Normal" ? (Verde, "#eaf5eb") : (Fuerte, "#fff0ea");
            return new Border { Background = B(f), CornerRadius = new CornerRadius(4), Padding = new Thickness(8, 2, 8, 3), HorizontalAlignment = HorizontalAlignment.Left, Child = T(t, c, true, 12.5) };
        }
        static Border Renglon(string anchos, bool cabeza, params UIElement[] celdas)
        {
            var g = new Grid { Margin = new Thickness(24, cabeza ? 9 : 11, 24, cabeza ? 9 : 11) }; int i = 0;
            foreach (var a in anchos.Split(' '))
            {
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = a.EndsWith("*") ? new GridLength(a == "*" ? 1 : double.Parse(a.TrimEnd('*'), System.Globalization.CultureInfo.InvariantCulture), GridUnitType.Star) : new GridLength(double.Parse(a)) });
                if (i < celdas.Length && celdas[i] != null) { var e = (FrameworkElement)celdas[i]; e.VerticalAlignment = VerticalAlignment.Center; if (i < celdas.Length - 1) e.Margin = new Thickness(0, 0, 16, 0); Grid.SetColumn(e, i); g.Children.Add(e); }
                i++;
            }
            return new Border { Child = g, Background = cabeza ? B("#fafafa") : Brushes.White, BorderBrush = Linea, BorderThickness = new Thickness(0, 1, 0, 0) };
        }
        static UIElement[] Titulos(params string[] t) => t.Select(x => (UIElement)T(x, Gris, true, 12)).ToArray();
        static StackPanel Fila_(params UIElement[] e) { var p = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center }; foreach (var x in e) if (x != null) p.Children.Add(x); return p; }

        void Mostrar(UIElement arriba, UIElement cabeza, UIElement lista, string pie, params UIElement[] botones)
        {
            var d = new DockPanel();
            var abajo = new DockPanel { Margin = new Thickness(24, 14, 24, 14) }; var der = Fila_(botones); DockPanel.SetDock(der, Dock.Right); abajo.Children.Add(der);
            var tp = T(pie, Gris); tp.VerticalAlignment = VerticalAlignment.Center; abajo.Children.Add(tp);
            var bp = new Border { Child = abajo, BorderBrush = Linea, BorderThickness = new Thickness(0, 1, 0, 0) }; DockPanel.SetDock(bp, Dock.Bottom); d.Children.Add(bp);
            foreach (var x in new[] { arriba, cabeza }) if (x != null) { DockPanel.SetDock(x, Dock.Top); d.Children.Add(x); }
            d.Children.Add(new ScrollViewer { Content = lista, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false });
            if (cabeza is Border cb && cb.Child is Grid cg)
            {
                // Los títulos se alinean con las columnas aunque aparezca la barra de desplazamiento.
                var sv = d.Children.OfType<ScrollViewer>().Last(); var m0 = cg.Margin;
                sv.ScrollChanged += (o, e) => cg.Margin = new Thickness(m0.Left, m0.Top, m0.Right + (sv.ComputedVerticalScrollBarVisibility == Visibility.Visible ? SystemParameters.VerticalScrollBarWidth : 0), m0.Bottom);
            }
            cuerpo.Children.Clear(); cuerpo.Children.Add(d);
        }
        static DockPanel Titulo(string a, string b, UIElement derecha = null)
        {
            var d = new DockPanel { Margin = new Thickness(24, 18, 24, 14) };
            if (derecha != null) { DockPanel.SetDock(derecha, Dock.Right); d.Children.Add(derecha); }
            d.Children.Add(Pila(T(a, null, true, 17), new TextBlock { Text = b, Foreground = Gris, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) })); return d;
        }
        StackPanel ConPestanas(DockPanel titulo)
        {
            var p = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(24, 0, 24, 0) }; string[] n = { "Con telemetría", "Todo lo instalado", "Sospechosos" };
            for (int i = 0; i < 3; i++)
            {
                int k = i; var b = new Button { Style = (Style)R["Plano"], Margin = new Thickness(0, 0, 26, 0), Content = new Border { BorderBrush = Naranja, BorderThickness = new Thickness(0, 0, 0, i == vista ? 3 : 0), Padding = new Thickness(0, 6, 0, i == vista ? 6 : 9), Child = T(n[i], i == vista ? Fuerte : Gris, i == vista) } };
                b.Click += (s, e) => Ver(k); p.Children.Add(b);
            }
            return Pila(titulo, p);
        }

        // ---------- pantallas ----------
        internal void PantallaRevisando(string que, double parte, string detalle, Action terminar)
        {
            var pista = new Border { Background = B("#eceef0"), CornerRadius = new CornerRadius(7), Height = 14, Margin = new Thickness(24, 14, 24, 12) }; var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(0.001, parte), GridUnitType.Star) }); g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(0.001, 1 - parte), GridUnitType.Star) });
            g.Children.Add(new Border { Background = Naranja, CornerRadius = new CornerRadius(7) }); pista.Child = g;
            var t = T(detalle); t.Margin = new Thickness(24, 0, 24, 0);
            Mostrar(Titulo("Revisando tu PC", "Miro qué programas se conectan y a dónde. Puedes seguir usando la PC. No se cambia nada y nadie recibe estos datos."), null, Pila(pista, t), que, terminar == null ? null : Boton("Terminar ahora", terminar, true));
            ((FrameworkElement)pista.Parent).VerticalAlignment = VerticalAlignment.Top;
        }

        internal async Task Vigilar()
        {
            var miCorte = corte = new CancellationTokenSource(); aviso = null;
            PantallaRevisando("Actualizando las listas de telemetría…", 0, "", null);
            await Task.Run(() => Parallel.ForEach(Listas.Todas, l => l.Actualizar(false)));
            await Task.Run(() => { Motor.BuscarAntivirus(); instalados = Motor.LeerInstalados(); });
            if (miCorte.IsCancellationRequested) return;
            var v = await Task.Run(() => { var x = new Vigia(); x.Empezar(); return x; });
            var inicio = DateTime.UtcNow; var total = TimeSpan.FromMinutes(Minutos);
            while (!miCorte.IsCancellationRequested && DateTime.UtcNow - inicio < total)
            {
                var falta = total - (DateTime.UtcNow - inicio);
                PantallaRevisando("Mientras más tiempo, más completo. Lo que se ve queda guardado para la próxima vez.", 1 - falta.TotalSeconds / total.TotalSeconds, "Faltan " + (int)falta.TotalMinutes + " min " + falta.Seconds.ToString("00") + " s     " + v.Ultimo, () => miCorte.Cancel());
                try { await Task.Delay(1000, miCorte.Token); } catch (TaskCanceledException) { }
            }
            aviso = v.Aviso;
            await Task.Run(() => v.Dispose());
            filas = await Task.Run(() => Motor.Revisar(instalados, v.Vistos.Values));
            Ver(0);
        }

        internal void Ver(int cual)
        {
            vista = cual;
            var lista = new StackPanel(); UIElement cabeza;
            var otros = Fila_(Boton("Listas", PantallaListas), Boton("Revisar de nuevo", async () => await Vigilar()));
            if (cual == 1) { VerInstalados(otros); return; }
            var ver = filas.Where(f => cual == 0 ? f.ConTelemetria || f.ConRespaldo : f.Sospechoso && !f.ConRespaldo).ToList();
            if (cual == 0) ver = ver.OrderBy(f => f.Consejo == "Bloquear" ? 0 : f.Consejo == "Opcional" ? 1 : 2).ToList();
            const string anchos = "190 * 215 215 90"; cabeza = Renglon(anchos, true, Titulos("Programa", "Qué hace", "Archivo o servicio", "Recomendación", "Bloquear"));
            foreach (var f in ver)
            {
                var nombre = new Button { Style = (Style)R["Plano"], HorizontalContentAlignment = HorizontalAlignment.Left, ToolTip = "Ver el detalle", Content = Pila(T(f.Nombre, null, true), Chico(f.Fabricante), Chico("Ver detalle", Fuerte)) };
                nombre.Click += (s, e) => PantallaDetalle(f);
                FrameworkElement mando;
                if (f.Estado == Estado.Bloqueado) mando = T("Bloqueado", Verde, true, 12);
                else if (f.Estado == Estado.YaApagado) mando = T("Ya apagado", Verde, true, 12);
                else if (!f.PuedeBloquear) mando = T("No se puede", Gris, false, 12);
                else
                {
                    var c = new CheckBox { Style = (Style)R["Interruptor"], IsChecked = f.Marcado, HorizontalAlignment = HorizontalAlignment.Left }; System.Windows.Automation.AutomationProperties.SetName(c, "Bloquear " + f.Nombre);
                    c.Click += (s, e) => { f.Marcado = c.IsChecked == true; if (f.Marcado && f.P == null && !f.Lugares.Any(x => x.Marcado && !x.Bloqueado)) foreach (var x in f.Lugares.Where(x => x.PorQueNo == null)) x.Marcado = true; Ver(vista); };
                    mando = c;
                }
                string pierde = f.Estado == Estado.YaApagado ? "Windows ya lo apagó porque usas " + Motor.Antivirus + "." : f.P?.Id == "defender" && Motor.Antivirus != null ? Motor.Antivirus + " debe estar activo." : f.Pierdes;
                lista.Children.Add(Renglon(anchos, false, nombre, T(f.Hace), Pila(T(f.Archivo, Fuerte, true, 12.5), Chico(f.Nota)), Pila(Etiqueta(f.Consejo), Chico(f.Error != null && f.Estado != Estado.Bloqueado ? f.Error : pierde, f.Error != null && f.Estado != Estado.Bloqueado ? Rojo : null)), mando));
            }
            if (ver.Count == 0) lista.Children.Add(new Border { Padding = new Thickness(24), Child = T("No se vio ninguno mientras miraba.", Gris) });
            int n = filas.Count(f => f.Marcado);
            var t = cual == 0 ? Titulo("Programas que envían datos", ver.Count + " en la lista. Marcados: " + n + ". Nada cambia hasta que presiones Aplicar." + (aviso == null ? "" : " " + aviso), otros)
                              : Titulo("Sospechosos", "Se conectaron solos, sin una ventana abierta, a sitios que no están en las listas. No es prueba de que te espíen.", otros);
            var ap = Boton(n == 1 ? "Aplicar 1 cambio" : "Aplicar " + n + " cambios", PantallaConfirmar, true); ap.IsEnabled = n > 0;
            Mostrar(ConPestanas(t), cabeza, lista, "Antes de aplicar se guarda cómo estaba todo.", Boton("Deshacer cambios", PantallaDeshacer), ap);
        }

        string busca = "";
        void VerInstalados(UIElement otros)
        {
            const string anchos = "* 260 300"; var lista = new StackPanel();
            void Llenar()
            {
                lista.Children.Clear();
                foreach (var i in instalados.Where(i => (i.Nombre + " " + i.Fabricante).IndexOf(busca, StringComparison.CurrentCultureIgnoreCase) >= 0))
                {
                    var suyas = filas.Where(f => i.Conocido != null ? f.P == i.Conocido : f.P == null && i.Carpeta.Length > 3 && (f.Ruta ?? "").StartsWith(i.Carpeta.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase)).ToList();
                    var (t, c) = i.Antivirus ? ("Tu antivirus: no se toca", Verde) : suyas.Any(f => f.Estado == Estado.Bloqueado) ? ("Bloqueado", Verde) : suyas.Any(f => f.Consejo == "Bloquear") ? ("Envía telemetría", Fuerte) : suyas.Any(f => f.Consejo == "Opcional") ? ("Posible telemetría", Ambar)
                        : suyas.Any(f => f.Sospechoso) ? ("Sospechoso", Ambar) : suyas.Count > 0 ? ("Normal", Verde) : ("No se conectó mientras miraba", Gris);
                    lista.Children.Add(Renglon(anchos, false, T(i.Nombre, null, true), T(i.Fabricante), T(t, c, c != Gris)));
                }
            }
            Llenar();
            var caja = new TextBox { Text = busca, Width = 250, Padding = new Thickness(8, 7, 8, 7), BorderBrush = B("#9aa1a4"), VerticalAlignment = VerticalAlignment.Center }; System.Windows.Automation.AutomationProperties.SetName(caja, "Buscar un programa");
            caja.TextChanged += (s, e) => { busca = caja.Text; Llenar(); };
            Mostrar(ConPestanas(Titulo("Todo lo instalado", instalados.Count + " programas que Windows tiene registrados.", Fila_(T("Buscar  ", Gris), caja, otros))), Renglon(anchos, true, Titulos("Programa", "Fabricante", "Resultado")), lista, "Las aplicaciones de la Tienda de Microsoft no salen aquí, pero sí se ven si se conectan.");
        }

        internal void PantallaDetalle(Fila f)
        {
            var p = new StackPanel(); void Dato(string a, string b, Brush c = null) { if (!string.IsNullOrEmpty(b)) { var r = Renglon("200 *", false, T(a, Gris), T(b, c, c != null)); r.BorderThickness = new Thickness(0); ((Grid)r.Child).Margin = new Thickness(24, 5, 24, 5); p.Children.Add(r); } }
            Dato("Qué hace", f.Hace); Dato("Fabricante", f.Fabricante); Dato("Archivo o servicio", f.Archivo, Fuerte); Dato("Dónde está", f.Ruta ?? "No encontré la carpeta."); 
            Dato("Cómo se bloquea", f.P?.Como ?? "Se cortan los sitios que marques abajo, para toda la PC. El programa no se toca. Si usa DNS seguro propio, puede saltarse el bloqueo."); Dato("Qué pierdes", f.Pierdes); Dato("Aviso", f.P?.Aviso, Rojo); Dato("Fuente", f.P?.Fuente ?? "Lo que se vio en tu PC, comparado con las listas."); Dato("Último problema", f.Error, Rojo);
            if (f.Lugares.Count > 0)
            {
                const string a = "300 90 * 90"; var h = Renglon(a, true, Titulos("Sitio", "Veces", "Lista o motivo", "Bloquear")); h.Margin = new Thickness(0, 12, 0, 0); p.Children.Add(h);
                foreach (var s in f.Lugares)
                {
                    FrameworkElement m; if (s.Bloqueado) m = T("Bloqueado", Verde, true, 12); else if (s.PorQueNo != null) m = T("No aplica", Gris, false, 12);
                    else { var c = new CheckBox { Style = (Style)R["Interruptor"], IsChecked = s.Marcado, HorizontalAlignment = HorizontalAlignment.Left }; System.Windows.Automation.AutomationProperties.SetName(c, "Bloquear " + s.Dominio); c.Click += (o, e) => { s.Marcado = c.IsChecked == true; f.Marcado = f.Lugares.Any(x => x.Marcado && !x.Bloqueado) || f.P != null && f.Marcado; }; m = c; }
                    p.Children.Add(Renglon(a, false, T(s.Dominio, s.Grupo == 1 ? Fuerte : null, s.Grupo == 1), T(s.Veces.ToString()), Pila(T(s.Lista == null ? "No está en las listas" : (s.Grupo == 1 ? "Telemetría: " : "Posible: ") + s.Lista + (string.IsNullOrEmpty(s.Categoria) ? "" : ", " + s.Categoria)), s.PorQueNo == null ? null : Chico(s.PorQueNo)), m));
                }
            }
            Mostrar(Titulo(f.Nombre, "Recomendación: " + f.Consejo), null, p, f.Estado == Estado.Bloqueado ? "Estado actual: bloqueado" : f.Estado == Estado.YaApagado ? "Estado actual: Windows ya lo apagó" : f.Estado == Estado.Parcial ? "Estado actual: bloqueado en parte" : "Estado actual: sin bloquear", Boton("Volver", () => Ver(vista == 1 ? 0 : vista), true));
        }

        internal void PantallaConfirmar()
        {
            var van = filas.Where(f => f.Marcado).ToList(); var p = new StackPanel { Margin = new Thickness(24, 0, 24, 16) };
            void Caja(string a, string b, bool riesgo) => p.Children.Add(new Border { Background = riesgo ? B("#fdecea") : Brushes.White, BorderBrush = riesgo ? B("#f3b7b1") : B("#dfe3e5"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(7), Padding = new Thickness(16, 12, 16, 12), Margin = new Thickness(0, 0, 0, 12), Child = Pila(T(a, riesgo ? Rojo : null, true), new TextBlock { Text = b, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 5, 0, 0) }) });
            var aj = van.Where(f => f.P != null && f.P.Aviso == null).Select(f => f.Nombre).ToList(); if (aj.Count > 0) Caja("Apagar el envío de datos", string.Join(", ", aj), false);
            foreach (var f in van.Where(f => f.P == null || f.P.Id == "adobe")) { var s = f.Lugares.Where(x => x.Marcado && !x.Bloqueado && x.PorQueNo == null).Select(x => x.Dominio).ToList(); if (s.Count > 0) Caja("Cortar sitios de " + f.Nombre, string.Join(", ", s), false); }
            foreach (var f in van.Where(f => f.P?.Aviso != null)) Caja(f.Nombre, f.P.Aviso, true);
            string n = van.Count == 1 ? "1 cambio" : van.Count + " cambios";
            Mostrar(Titulo("Vas a aplicar " + n, "Antes se guarda cómo estaba todo, para poder deshacerlo."), null, p, "Cierra los navegadores antes, o vuelve a abrirlos después.", Boton("Cancelar", () => Ver(0)), Boton("Aplicar " + n, async () => await Aplicar(van), true));
        }
        async Task Aplicar(List<Fila> van)
        {
            foreach (var f in van) { Mostrar(Titulo("Aplicando", f.Nombre), null, new StackPanel(), "Espera un momento…"); await Task.Run(() => Motor.Aplicar(f)); f.Marcado = false; }
            PantallaResultado(van);
        }
        internal void PantallaResultado(List<Fila> van)
        {
            const string a = "260 170 *"; var p = new StackPanel(); int bien = 0;
            foreach (var f in van)
            {
                bool ok = f.Estado == Estado.Bloqueado && f.Error == null; string d = f.Error ?? f.P?.Hecho ?? "Sus sitios quedaron cortados";
                if (ok && f.P?.Id == "defender" && AccionServicio.Corriendo("WinDefend")) { ok = false; d = "Envío a Microsoft apagado, pero Windows mantiene Defender encendido."; }
                if (ok) bien++;
                p.Children.Add(Renglon(a, false, T(f.Nombre, null, true), T(ok ? "Bloqueado" : f.Estado == Estado.Activo ? "No se pudo" : "En parte", ok ? Verde : Rojo, true), T(d)));
            }
            int mal = van.Count - bien;
            Mostrar(Titulo((bien == 1 ? "1 cambio aplicado" : bien + " cambios aplicados") + (mal > 0 ? ", " + mal + (mal == 1 ? " pendiente" : " pendientes") : ""), "Volví a leer cada ajuste después de cambiarlo."), Renglon(a, true, Titulos("Programa", "Resultado", "Detalle")), p, "", Boton("Deshacer cambios", PantallaDeshacer), Boton("Listo", () => Ver(0), true));
        }
        internal void PantallaDeshacer()
        {
            const string a = "300 * 130"; var p = new StackPanel(); var hay = filas.Where(f => f.ConRespaldo).ToList();
            foreach (var f in hay) { var s = f.Lugares.Count(x => x.Bloqueado); p.Children.Add(Renglon(a, false, Pila(T(f.Nombre, null, true), Chico(f.Archivo)), T((f.P != null ? "Sus ajustes vuelven a como estaban. " : "") + (s > 0 ? "Se abre el paso a " + s + (s == 1 ? " sitio." : " sitios.") : "") + (f.Error != null ? " " + f.Error : "")), Boton("Deshacer", async () => await Deshacer(new List<Fila> { f })))); }
            if (hay.Count == 0) p.Children.Add(new Border { Padding = new Thickness(24), Child = T("No hay cambios de este programa para deshacer.", Gris) });
            var todo = Boton("Deshacer todo", async () => await Deshacer(hay), true); todo.IsEnabled = hay.Count > 0;
            Mostrar(Titulo("Deshacer cambios", "Devuelve cada cosa a como estaba antes."), Renglon(a, true, Titulos("Programa", "Qué pasa", "")), p, "Haz esto antes de borrar el programa si quieres dejar todo como estaba.", Boton("Volver", () => Ver(0)), todo);
        }
        async Task Deshacer(List<Fila> van)
        {
            foreach (var f in van) { Mostrar(Titulo("Deshaciendo", f.Nombre), null, new StackPanel(), "Espera un momento…"); await Task.Run(() => Motor.Deshacer(f)); }
            PantallaDeshacer();
        }
        internal void PantallaListas()
        {
            const string a = "230 105 * 210"; var p = new StackPanel(); var cajas = new Dictionary<Lista, TextBox>();
            foreach (var l in Listas.Todas)
            {
                var c = cajas[l] = new TextBox { Text = l.Url, Padding = new Thickness(6), FontSize = 11.5, BorderBrush = B("#9aa1a4") }; System.Windows.Automation.AutomationProperties.SetName(c, "Dirección de " + l.Nombre);
                p.Children.Add(Renglon(a, false, Pila(T(l.Nombre, null, true), Chico(l.Grupo == 1 ? "Telemetría" : "Posible telemetría")), T(l.Sitios.Count.ToString("N0")), c, Pila(T(l.Estado, l.Estado == "Al día" ? Verde : Rojo, true, 12), Chico(l.Fecha == null ? "" : "Guardada: " + l.Fecha.Value.ToString("dd/MM/yyyy")))));
            }
            async void Ir(bool original)
            {
                foreach (var x in cajas) { string u = original ? x.Key.Original : x.Value.Text.Trim(); if (u != x.Key.Url) { if (!u.StartsWith("https://")) { MessageBox.Show(this, "La dirección de " + x.Key.Nombre + " debe empezar con https://", Title); return; } x.Key.Url = u; } }
                Mostrar(Titulo("Actualizando las listas", "Bajo solo lo que cambió."), null, new StackPanel(), "Espera un momento…"); await Task.Run(() => Parallel.ForEach(Listas.Todas, l => l.Actualizar(true))); PantallaListas();
            }
            Mostrar(Titulo("Listas de telemetría", "Se actualizan solas una vez al día, cuando abres el programa. Si una deja de funcionar, puedes poner aquí su dirección nueva."), Renglon(a, true, Titulos("Lista", "Sitios", "Dirección", "Estado")), p, "", Boton("Volver", () => Ver(vista)), Boton("Direcciones originales", () => Ir(true)), Boton("Guardar y actualizar", () => Ir(false), true));
        }
    }
}
