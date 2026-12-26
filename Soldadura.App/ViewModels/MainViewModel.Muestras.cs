using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Soldadura.Core.Modelo;

namespace Soldadura.App.ViewModels;

/// <summary>Cortes: alta, baja, reparto, pegado, orden, deshacer y ejemplos.</summary>
public partial class MainViewModel
{
    private const int MaxDeshacer = 20;
    private readonly LinkedList<List<(Muestra Modelo, string? Carpeta)>> _deshacer = new();

    [ObservableProperty] private MuestraViewModel? _muestraSeleccionada;

    private bool Circular => Tipo == TipoSoldadura.Circular;

    private void RecordarMuestras()
    {
        _deshacer.AddLast(Muestras.Select(m => (m.AModelo(), m.CarpetaBase)).ToList());
        if (_deshacer.Count > MaxDeshacer) _deshacer.RemoveFirst();
        DeshacerMuestrasCommand.NotifyCanExecuteChanged();
    }

    private bool PuedeDeshacer() => _deshacer.Count > 0;

    [RelayCommand(CanExecute = nameof(PuedeDeshacer))]
    private void DeshacerMuestras()
    {
        if (_deshacer.Last is not { } ultimo) return;
        _deshacer.RemoveLast();
        using (SinMarcarCambios())
        {
            Muestras.Clear();
            foreach (var (modelo, carpeta) in ultimo.Value) Muestras.Add(MuestraViewModel.Desde(modelo, carpeta));
        }
        MarcarCambio();
        DeshacerMuestrasCommand.NotifyCanExecuteChanged();
    }

    private double PosicionNueva() => Circular
        ? LogicaMuestras.SiguienteAngulo(Muestras.Select(m => m.AnguloOPosicion))
        : LogicaMuestras.SiguientePosicion(Muestras.Select(m => m.AnguloOPosicion).ToList());

    [RelayCommand]
    private void AgregarMuestra()
    {
        RecordarMuestras();
        var nueva = new MuestraViewModel { NumeroMuestra = Muestras.Count + 1, AnguloOPosicion = PosicionNueva() };
        Muestras.Add(nueva);
        MuestraSeleccionada = nueva;
    }

    /// <summary>n cortes vacíos repartidos por igual (lineal: cada 10 mm).</summary>
    [RelayCommand]
    private void GenerarCortes(int n)
    {
        if (n < 1) return;
        if (Muestras.Any(m => !m.EstaVacia)
            && !_dialogos.Confirmar($"Se reemplazarán los cortes actuales por {n} cortes vacíos. ¿Continuar?", "Generar cortes"))
            return;

        RecordarMuestras();
        Muestras.Clear();
        for (int i = 0; i < n; i++)
            Muestras.Add(new MuestraViewModel { NumeroMuestra = i + 1, AnguloOPosicion = Circular ? 360.0 * i / n : 10.0 * i });
        MuestraSeleccionada = Muestras[0];
    }

    [RelayCommand]
    private void DuplicarMuestra()
    {
        if (MuestraSeleccionada is not { } origen) return;
        RecordarMuestras();
        var modelo = origen.AModelo();
        modelo.RutaImagen = modelo.RutaOverlay = null;
        modelo.MarcasMedicion = null;
        modelo.EscalaMmPorPixel = null;
        modelo.EscalaSinConfirmar = null;
        modelo.ModoCaptura = ModoCaptura.AnotacionDirecta;
        var copia = MuestraViewModel.Desde(modelo, origen.CarpetaBase);
        Muestras.Insert(Muestras.IndexOf(origen) + 1, copia);
        Renumerar();
        MuestraSeleccionada = copia;
    }

    [RelayCommand]
    private void QuitarMuestra()
    {
        if (MuestraSeleccionada is null) return;
        RecordarMuestras();
        Muestras.Remove(MuestraSeleccionada);
        Renumerar();
    }

    private void Renumerar()
    {
        for (int i = 0; i < Muestras.Count; i++) Muestras[i].NumeroMuestra = i + 1;
    }

    /// <summary>Pega filas (ángulo, cercano, lejano, profundidad, exceso) como ayuda de captura.</summary>
    [RelayCommand]
    private void PegarDesdePortapapeles()
    {
        string texto;
        try { texto = _dialogos.LeerPortapapeles(); }
        catch (Exception ex)
        {
            Notificar($"No se pudo leer el portapapeles: {Explicar(ex)}", NivelMensaje.Error);
            return;
        }

        var (filas, omitidas) = LogicaMuestras.LeerTexto(texto);
        string aviso = omitidas.Count == 0 ? "" : $" Líneas omitidas: {string.Join(", ", omitidas.Take(10))}{(omitidas.Count > 10 ? "…" : "")}.";
        if (filas.Count == 0)
        {
            Notificar("No hay filas que pegar (ángulo, cercano, lejano, profundidad y exceso opcional, separados por tabulador o «;»)." + aviso, NivelMensaje.Aviso);
            return;
        }

        RecordarMuestras();
        foreach (var f in filas)
        {
            var destino = Muestras.FirstOrDefault(m => m.EstaVacia && Math.Abs(m.AnguloOPosicion - f.Angulo) < 1e-3);
            bool nueva = destino is null;
            destino ??= new MuestraViewModel { NumeroMuestra = Muestras.Count + 1, AnguloOPosicion = f.Angulo };
            destino.DistanciaBordeCercano = f.Cercano;
            destino.DistanciaBordeLejano = f.Lejano;
            destino.Profundidad = f.Profundidad;
            if (f.Exceso is double e) destino.ExcesoCordon = e;
            if (nueva) Muestras.Add(destino);
        }
        Notificar($"Se pegaron {filas.Count} cortes." + aviso, omitidas.Count == 0 ? NivelMensaje.Ok : NivelMensaje.Aviso);
    }

    [RelayCommand]
    private void OrdenarPorNumero() => OrdenarMuestras(m => m.NumeroMuestra);

    [RelayCommand]
    private void OrdenarPorAngulo() => OrdenarMuestras(m => m.AnguloOPosicion);

    private void OrdenarMuestras(Func<MuestraViewModel, double> clave)
    {
        if (Muestras.Count < 2) return;
        RecordarMuestras();
        var seleccion = MuestraSeleccionada;
        var ordenadas = Muestras.OrderBy(clave).ToList();
        Muestras.Clear();
        foreach (var m in ordenadas) Muestras.Add(m);
        MuestraSeleccionada = seleccion;
    }

    // ── Validación ───────────────────────────────────────────────────────────────

    private void ValidarMuestras()
    {
        foreach (var m in Muestras)
        {
            var bloqueos = new List<string>();
            var avisos = new List<string>();
            if (!m.EstaVacia)
            {
                if (m.DistanciaBordeCercano < 0 || m.DistanciaBordeLejano < 0 || m.Profundidad < 0 || m.ExcesoCordon < 0)
                    bloqueos.Add("hay un valor negativo");
                if (m.DistanciaBordeLejano <= m.DistanciaBordeCercano)
                    bloqueos.Add("el borde lejano debe ser mayor que el cercano");
                if (m.Profundidad == 0)
                    bloqueos.Add("falta la profundidad");
                if (Espesor > 0 && m.Profundidad > Espesor)
                    avisos.Add("la profundidad supera el espesor");
                if (m.EscalaSinConfirmar == true)
                    avisos.Add("medido en pantalla con la escala sin confirmar (calibra y vuelve a medir)");
            }
            if (Muestras.Any(o => !ReferenceEquals(o, m) && MismaPosicion(o.AnguloOPosicion, m.AnguloOPosicion)))
                avisos.Add(Circular ? "ángulo repetido" : "posición repetida");

            m.Bloqueante = bloqueos.Count > 0;
            m.Problema = string.Join("; ", bloqueos.Concat(avisos));
        }
    }

    private bool MismaPosicion(double a, double b) => Circular
        ? Math.Abs(Math.IEEERemainder(a - b, 360)) < 0.01
        : Math.Abs(a - b) < 0.001;

    // ── Ejemplos ─────────────────────────────────────────────────────────────────

    [RelayCommand]
    private void CargarEjemplo() => CargarDemostracion(noPasa: false);

    [RelayCommand]
    private void CargarEjemploNoPasa() => CargarDemostracion(noPasa: true);

    private void CargarDemostracion(bool noPasa)
    {
        if (EstaOcupado() || !ConfirmarDescartarCambios()) return;

        static Muestra M(int n, double angulo, double cercano, double lejano, double profundidad) => new()
        {
            NumeroMuestra = n, Orden = n, AnguloOPosicion = angulo,
            DistanciaBordeCercano = cercano, DistanciaBordeLejano = lejano, Profundidad = profundidad
        };

        AplicarEstudio(new Estudio
        {
            IdPieza = "DEMO-1", NumeroPuesta = 1, Fecha = DateTime.Today, ZonaPieza = "Brida A",
            Tipo = TipoSoldadura.Circular,
            ModeloReferencia = Soldadura.Core.Modelo.ModeloReferencia.DatumPlanoExterno,
            TieneMarcaCero = true,
            Objetivo = new GeometriaObjetivo { ProfundidadObjetivo = 3.0, Espesor = 5.0 },
            Especificaciones = new Especificaciones { Fuente = "Ejemplo", ProfundidadMinima = 2.6 },
            // Predomina el descentrado, para que se vea el ajuste X/Y que recomienda la app.
            Muestras = noPasa
                ?
                [
                    M(1, 0, 1.79, 2.65, 3.05), M(2, 90, 1.50, 2.50, 3.00),
                    M(3, 180, 1.18, 1.98, 3.02), M(4, 270, 1.41, 2.19, 2.45)
                ]
                :
                [
                    M(1, 0, 1.55, 2.41, 3.05), M(2, 90, 1.47, 2.47, 3.00),
                    M(3, 180, 1.43, 2.23, 3.02), M(4, 270, 1.44, 2.22, 2.94)
                ]
        }, null);
        if (PaginaActual == Pagina.Estudios) PaginaActual = Pagina.Resultados;
        Notificar($"Ejemplo cargado (debería dar {(noPasa ? "NO PASA" : "PASA")}).", NivelMensaje.Info);
    }
}
