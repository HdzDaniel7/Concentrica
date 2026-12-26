using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Soldadura.Core.Analisis;
using Soldadura.Core.Modelo;
using Soldadura.Core.Persistencia;

namespace Soldadura.App.ViewModels;

/// <summary>
/// VM del panel "Tendencia de runout": carga las puestas guardadas de la pieza actual,
/// calcula la regresión lineal de runout y proyecta cuándo se superará el límite.
/// </summary>
public partial class TendenciaViewModel : ObservableObject
{
    private readonly MainViewModel _main;
    private readonly EstudioRepositorio _repo = new();

    public TendenciaViewModel(MainViewModel main) => _main = main;

    [ObservableProperty] private string _estado = "Pulsa 'Analizar tendencia' para calcular la serie de runout.";
    [ObservableProperty] private string _resumen = "";
    [ObservableProperty] private IReadOnlyList<PuntoTendencia> _puntos = [];
    [ObservableProperty] private double? _runoutMaximo;
    [ObservableProperty] private double _pendiente;
    [ObservableProperty] private double _ordenada;
    [ObservableProperty] private int? _puestaCruceLimite;

    private void Vaciar(string estado)
    {
        Puntos = [];
        Pendiente = Ordenada = 0;
        PuestaCruceLimite = null;
        Resumen = "";
        Estado = estado;
    }

    [RelayCommand]
    private async Task AnalizarTendenciaAsync()
    {
        string raiz = _main.RaizHistorial;
        string idPieza = _main.IdPieza;

        if (_main.Tipo != TipoSoldadura.Circular)
        {
            Vaciar("La tendencia de runout solo aplica a soldaduras circulares.");
            return;
        }
        if (string.IsNullOrWhiteSpace(raiz) || string.IsNullOrWhiteSpace(idPieza))
        {
            Vaciar("Establece la carpeta raíz y el Id de pieza antes de analizar la tendencia.");
            return;
        }

        try
        {
            var (serie, omitidos) = await Task.Run(() => LeerSerie(raiz, idPieza));
            if (serie.Count == 0)
            {
                Vaciar($"No hay puestas circulares guardadas para la pieza '{idPieza}'.");
                return;
            }

            double? limite = _main.EvaluarRunout && _main.RunoutMaximo > 0 ? _main.RunoutMaximo : null;
            var resultado = MotorTendencia.Analizar(serie, limite);

            RunoutMaximo = limite;
            Ordenada = resultado.OrdenadaRunout;
            Pendiente = resultado.PendienteRunout;
            PuestaCruceLimite = resultado.PuestaCruceLimite;
            Puntos = resultado.Puntos;
            Resumen = resultado.Mensaje;
            Estado = $"Serie calculada: {resultado.Puntos.Count} puestas de '{idPieza}'."
                + (omitidos > 0 ? $" {omitidos} estudio(s) no se pudieron incluir." : "");
        }
        catch (Exception ex)
        {
            Vaciar($"No se pudo calcular la tendencia: {MainViewModel.Explicar(ex)}");
        }
    }

    private (List<(int puesta, DateTime fecha, ResultadoAnalisis r)>, int) LeerSerie(string raiz, string idPieza)
    {
        var serie = new List<(int, DateTime, ResultadoAnalisis)>();
        int omitidos = 0;
        foreach (var res in _repo.Listar(raiz).Where(r => r.IdPieza == idPieza))
        {
            try
            {
                var estudio = _repo.Cargar(res.Carpeta);
                estudio.Muestras.RemoveAll(m => m.DistanciaBordeCercano == 0 && m.DistanciaBordeLejano == 0 && m.Profundidad == 0);
                if (estudio.Muestras.Count == 0) continue;
                var perfil = estudio.ConstruirPerfil();
                if (perfil.Tipo != TipoSoldadura.Circular) continue;
                serie.Add((estudio.NumeroPuesta, estudio.Fecha, MotorAnalisis.Analizar(estudio, perfil)));
            }
            catch (Exception) { omitidos++; }
        }
        return (serie, omitidos);
    }
}
