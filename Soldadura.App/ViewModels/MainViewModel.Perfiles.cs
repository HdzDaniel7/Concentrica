using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Soldadura.Core.Modelo;

namespace Soldadura.App.ViewModels;

/// <summary>Plantillas de perfil guardadas en la carpeta raíz.</summary>
public partial class MainViewModel
{
    private List<string> _zonasCatalogo = new();
    private string _descripcionPerfil = "";

    [ObservableProperty] private string? _perfilSeleccionado;
    [ObservableProperty] private string _nombrePerfil = "";

    // Elegir en la lista ya aplica la plantilla; solo se pregunta si pisaría tolerancias editadas.
    partial void OnPerfilSeleccionadoChanged(string? value)
    {
        if (value is null || _suprimir > 0) return;
        if (_especificacionesEditadas
            && !_dialogos.Confirmar($"La plantilla «{value}» reemplazará las tolerancias que editaste. ¿Aplicarla?", "Cargar plantilla"))
            return;
        CargarPerfil();
    }

    [RelayCommand]
    private void GuardarPerfil()
    {
        if (string.IsNullOrWhiteSpace(RaizHistorial)) ElegirRaiz();
        if (string.IsNullOrWhiteSpace(RaizHistorial)) return;
        string nombre = NombrePerfil.Trim();
        if (nombre.Length == 0) { Notificar("Escribe un nombre para la plantilla.", NivelMensaje.Aviso); return; }

        try
        {
            _perfilRepo.Guardar(RaizHistorial, new PlantillaPerfil
            {
                Nombre = nombre,
                Descripcion = _descripcionPerfil,
                ZonasCatalogo = _zonasCatalogo,
                Tipo = Tipo,
                ModeloReferencia = this.ModeloReferencia,
                GeometriaObjetivo = ConstruirObjetivo(),
                Especificaciones = ConstruirEspecificaciones(),
                TieneMarcaCero = TieneMarcaCero,
                CoefFocoZ = CoefFocoZ,
                NombreEjeX = NombreEjeX,
                NombreEjeY = NombreEjeY,
                NombreEjeZ = NombreEjeZ,
                AnguloEjesGrados = AnguloEjesGrados,
                EjeYAntihorario = EjeYAntihorario
            });
            _perfilCargado = nombre;
            _especificacionesEditadas = false;
            RefrescarPerfiles();
            using (SinMarcarCambios()) PerfilSeleccionado = nombre;
            Notificar($"Plantilla «{nombre}» guardada.", NivelMensaje.Ok);
        }
        catch (Exception ex) { Notificar($"No se pudo guardar la plantilla: {Explicar(ex)}", NivelMensaje.Error); }
    }

    [RelayCommand]
    private void CargarPerfil()
    {
        if (PerfilSeleccionado is null) { Notificar("Selecciona una plantilla en la lista.", NivelMensaje.Aviso); return; }
        try
        {
            var p = _perfilRepo.Cargar(RaizHistorial, PerfilSeleccionado);
            using (SinMarcarCambios())
            {
                Tipo = p.Tipo;
                ModeloReferencia = p.ModeloReferencia;
                if (p.TieneMarcaCero is bool marca) TieneMarcaCero = marca;
                _radioObjetivo = p.GeometriaObjetivo.RadioObjetivo;
                ProfundidadObjetivo = p.GeometriaObjetivo.ProfundidadObjetivo;
                Espesor = p.GeometriaObjetivo.Espesor;
                if (p.GeometriaObjetivo.AnchoObjetivo is double ancho) AnchoObjetivo = ancho;
                AplicarEspecificaciones(p.Especificaciones, p.GeometriaObjetivo.AnchoObjetivo.HasValue);
                AplicarEjes(new EjesRobot
                {
                    NombreX = p.NombreEjeX, NombreY = p.NombreEjeY, NombreZ = p.NombreEjeZ,
                    AnguloGrados = p.AnguloEjesGrados, YAntihorario = p.EjeYAntihorario
                });
                CoefFocoZ = p.CoefFocoZ;
                NombrePerfil = p.Nombre;
                _perfilCargado = p.Nombre;
                _zonasCatalogo = p.ZonasCatalogo ?? new();
                _descripcionPerfil = p.Descripcion;
            }
            _especificacionesEditadas = false;
            MarcarCambioSiHayTrabajo();
            Notificar($"Plantilla «{p.Nombre}» aplicada.", NivelMensaje.Ok);
        }
        catch (Exception ex) { Notificar($"No se pudo cargar la plantilla: {Explicar(ex)}", NivelMensaje.Error); }
    }

    /// <summary>Aplicar una plantilla a un estudio en blanco no es trabajo que se pueda perder.</summary>
    private void MarcarCambioSiHayTrabajo()
    {
        if (HayCambios || Muestras.Count > 0 || !string.IsNullOrWhiteSpace(IdPieza)) MarcarCambio();
        else RefrescarTodo();
    }

    [RelayCommand]
    private void EliminarPerfil()
    {
        if (PerfilSeleccionado is null) return;
        if (!_dialogos.Confirmar($"¿Eliminar la plantilla «{PerfilSeleccionado}»?", "Confirmar eliminación")) return;
        try
        {
            _perfilRepo.Eliminar(RaizHistorial, PerfilSeleccionado);
            RefrescarPerfiles();
            Notificar("Plantilla eliminada.", NivelMensaje.Ok);
        }
        catch (Exception ex) { Notificar($"No se pudo eliminar la plantilla: {Explicar(ex)}", NivelMensaje.Error); }
    }

    private void RefrescarPerfiles()
    {
        PerfilesDisponibles.Clear();
        if (string.IsNullOrWhiteSpace(RaizHistorial)) return;
        try
        {
            foreach (var n in _perfilRepo.Listar(RaizHistorial)) PerfilesDisponibles.Add(n);
        }
        catch (Exception ex) { Notificar($"No se pudieron leer las plantillas: {Explicar(ex)}", NivelMensaje.Error); }
    }
}
