using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using Soldadura.Core.Imagen;
using Soldadura.Core.Modelo;

namespace Soldadura.App.ViewModels;

/// <summary>
/// Una fila editable de captura (AnotacionDirecta). Expone los derivados AnchoCordon y
/// PosicionCentral en vivo para que el DataGrid los refresque al teclear.
/// </summary>
public partial class MuestraViewModel : ObservableObject
{
    [ObservableProperty] private int _numeroMuestra;
    [ObservableProperty] private double _anguloOPosicion;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AnchoCordon))]
    [NotifyPropertyChangedFor(nameof(PosicionCentral))]
    [NotifyPropertyChangedFor(nameof(EstaVacia))]
    private double _distanciaBordeCercano;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AnchoCordon))]
    [NotifyPropertyChangedFor(nameof(PosicionCentral))]
    [NotifyPropertyChangedFor(nameof(EstaVacia))]
    private double _distanciaBordeLejano;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(EstaVacia))]
    private double _profundidad;

    [ObservableProperty] private double _excesoCordon;
    [ObservableProperty] private CalidadMedicion _calidadMedicion = CalidadMedicion.Metrologica;
    [ObservableProperty] private ModoCaptura _modoCaptura = ModoCaptura.AnotacionDirecta;
    [ObservableProperty] private string? _zonaPieza;

    // --- Medición en pantalla (opcional) ---
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(RutaImagenAbsoluta))]
    private string? _rutaImagen;

    [ObservableProperty] private string? _rutaOverlay;
    [ObservableProperty] private double? _escalaMmPorPixel;
    [ObservableProperty] private MarcasMedicion? _marcasMedicion;

    /// <summary>true si se midió en pantalla con una escala que nadie confirmó.</summary>
    [ObservableProperty] private bool? _escalaSinConfirmar;

    /// <summary>Carpeta del estudio contra la que se resuelven las rutas relativas.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(RutaImagenAbsoluta))]
    private string? _carpetaBase;

    // --- Validación (la calcula el MainViewModel, que conoce el espesor y los demás cortes) ---
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TieneProblema))]
    private string _problema = "";

    /// <summary>true si el problema impide analizar (no es solo una advertencia).</summary>
    [ObservableProperty] private bool _bloqueante;

    public bool TieneProblema => Problema.Length > 0;

    /// <summary>Sin ninguna medida capturada todavía.</summary>
    public bool EstaVacia => DistanciaBordeCercano == 0 && DistanciaBordeLejano == 0 && Profundidad == 0;

    public double AnchoCordon => DistanciaBordeLejano - DistanciaBordeCercano;
    public double PosicionCentral => (DistanciaBordeCercano + DistanciaBordeLejano) / 2.0;

    public string? RutaImagenAbsoluta =>
        RutaImagen is null || Path.IsPathRooted(RutaImagen) || string.IsNullOrWhiteSpace(CarpetaBase)
            ? RutaImagen
            : Path.Combine(CarpetaBase, RutaImagen);

    public Muestra AModelo() => new()
    {
        NumeroMuestra = NumeroMuestra,
        Orden = NumeroMuestra,
        AnguloOPosicion = AnguloOPosicion,
        DistanciaBordeCercano = DistanciaBordeCercano,
        DistanciaBordeLejano = DistanciaBordeLejano,
        Profundidad = Profundidad,
        ExcesoCordon = ExcesoCordon,
        CalidadMedicion = CalidadMedicion,
        ModoCaptura = ModoCaptura,
        ZonaPieza = ZonaPieza,
        RutaImagen = RutaImagen,
        RutaOverlay = RutaOverlay,
        EscalaMmPorPixel = EscalaMmPorPixel,
        MarcasMedicion = MarcasMedicion,
        EscalaSinConfirmar = EscalaSinConfirmar
    };

    public static MuestraViewModel Desde(Muestra m, string? carpetaBase = null) => new()
    {
        NumeroMuestra = m.NumeroMuestra,
        AnguloOPosicion = m.AnguloOPosicion,
        DistanciaBordeCercano = m.DistanciaBordeCercano,
        DistanciaBordeLejano = m.DistanciaBordeLejano,
        Profundidad = m.Profundidad,
        ExcesoCordon = m.ExcesoCordon,
        CalidadMedicion = m.CalidadMedicion,
        ModoCaptura = m.ModoCaptura,
        ZonaPieza = m.ZonaPieza,
        RutaImagen = m.RutaImagen,
        RutaOverlay = m.RutaOverlay,
        EscalaMmPorPixel = m.EscalaMmPorPixel,
        MarcasMedicion = m.MarcasMedicion,
        EscalaSinConfirmar = m.EscalaSinConfirmar,
        CarpetaBase = carpetaBase
    };
}
