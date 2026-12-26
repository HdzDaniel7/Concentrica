using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Soldadura.App.Controls.Diagramas;
using Soldadura.Core.Modelo;
using Soldadura.Core.Normas;

namespace Soldadura.App.ViewModels;

/// <summary>Datos que consumen los diagramas (puntos por corte y límites vigentes).</summary>
public partial class MainViewModel
{
    [ObservableProperty] private IReadOnlyList<PuntoPolar> _puntosDiagrama = [];

    public double? ProfundidadMinimaVigente => EvaluarProfundidadMin ? ProfundidadMinima : null;
    public double? ProfundidadMaximaVigente => EvaluarProfundidadMax ? ProfundidadMaxima : null;
    public double? AnchoObjetivoVigente => EvaluarAncho ? AnchoObjetivo : null;
    public double? ExcesoMaximoVigente => EvaluarExceso ? ExcesoCordonMaximo : null;

    partial void OnMuestraSeleccionadaChanged(MuestraViewModel? value) => ActualizarDiagramas();

    private void ActualizarDiagramas()
    {
        PuntosDiagrama = ConstruirPuntos(Muestras, MuestraSeleccionada,
            ModelosReferencia.TieneDatumExterno(this.ModeloReferencia), ConstruirEspecificaciones(), ConstruirObjetivo());
        OnPropertyChanged(nameof(ProfundidadMinimaVigente));
        OnPropertyChanged(nameof(ProfundidadMaximaVigente));
        OnPropertyChanged(nameof(AnchoObjetivoVigente));
        OnPropertyChanged(nameof(ExcesoMaximoVigente));
    }

    /// <summary>
    /// Un punto por corte; el semáforo usa los límites por corte con su margen, igual que
    /// <see cref="MotorNormas"/>. Sin datum externo no hay posición que dibujar (NaN).
    /// </summary>
    internal static IReadOnlyList<PuntoPolar> ConstruirPuntos(IEnumerable<MuestraViewModel> muestras,
        MuestraViewModel? seleccionada, bool conDatum, Especificaciones spec, GeometriaObjetivo objetivo)
    {
        var norma = ReglasDeEspecificaciones.Construir(spec);
        return muestras.Select(m =>
        {
            var estado = m.EstaVacia || m.Bloqueante
                ? EstadoPunto.SinDatos
                : MotorNormas.EvaluarCorte(norma, spec.Nivel, objetivo, m.AModelo()) switch
                {
                    Veredicto.NoPasa => EstadoPunto.Fuera,
                    Veredicto.Revisar => EstadoPunto.Revisar,
                    _ => EstadoPunto.Ok
                };
            return new PuntoPolar(m.NumeroMuestra, m.AnguloOPosicion,
                conDatum ? m.PosicionCentral : double.NaN, estado, ReferenceEquals(m, seleccionada));
        }).ToList();
    }

    [RelayCommand]
    private void SeleccionarCorte(int numero) =>
        MuestraSeleccionada = Muestras.FirstOrDefault(m => m.NumeroMuestra == numero) ?? MuestraSeleccionada;
}
