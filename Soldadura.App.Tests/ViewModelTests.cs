using System.IO;
using System.Windows.Controls;
using System.Windows.Data;
using Soldadura.App.Controls.Diagramas;
using Soldadura.App.Converters;
using Soldadura.App.ViewModels;
using Soldadura.Core.Imagen;
using Soldadura.Core.Modelo;
using Soldadura.Core.Normas;
using Soldadura.Core.Persistencia;

namespace Soldadura.App.Tests;

/// <summary>Diálogos simulados: ninguna prueba muestra ventanas.</summary>
internal sealed class DialogosFalsos : IDialogos
{
    public RespuestaDialogo Respuesta = RespuestaDialogo.Cancelar;
    public int Preguntas;
    public string Portapapeles = "";

    public RespuestaDialogo PreguntarSiNoCancelar(string mensaje, string titulo) { Preguntas++; return Respuesta; }
    public bool RespuestaConfirmar = true;
    public string UltimaConfirmacion = "";
    public bool Confirmar(string mensaje, string titulo, bool noPorDefecto) { UltimaConfirmacion = mensaje; return RespuestaConfirmar; }
    public string? Carpeta;
    public string[] Archivos = [];
    public string? ElegirCarpeta(string titulo, string? carpetaInicial) => Carpeta;
    public IReadOnlyList<string> ElegirArchivos(string titulo, string filtro, string? carpetaInicial) => Archivos;
    public string? ElegirDestino(string titulo, string filtro, string nombreSugerido) => null;
    public string LeerPortapapeles() => Portapapeles;
    public void CopiarAlPortapapeles(string texto) => Portapapeles = texto;
    public void Abrir(string ruta) { }
}

public sealed class ViewModelTests : IDisposable
{
    private readonly string _carpeta = Directory.CreateTempSubdirectory("concentrica-app-").FullName;
    private readonly DialogosFalsos _dialogos = new();

    public void Dispose() => Directory.Delete(_carpeta, recursive: true);

    private MainViewModel CrearVm() => new(
        ConfiguracionApp.Cargar(Path.Combine(_carpeta, "config.json")),
        _dialogos,
        Path.Combine(_carpeta, "borrador.json"));

    private static Estudio EstudioDePrueba() => new()
    {
        IdPieza = "A12", NumeroPuesta = 3, Fecha = new DateTime(2026, 1, 2),
        Tipo = TipoSoldadura.Circular,
        ModeloReferencia = ModeloReferencia.DosFeatures,
        TieneMarcaCero = true,
        Ejes = new EjesRobot { NombreX = "J1", NombreY = "J2", NombreZ = "J3", AnguloGrados = 90 },
        CoefFocoZ = 0.5,
        PerfilNombre = "Brida",
        Objetivo = new GeometriaObjetivo { ProfundidadObjetivo = 2.0, Espesor = 5.0 },
        Muestras = Enumerable.Range(0, 4).Select(i => new Muestra
        {
            NumeroMuestra = i + 1, AnguloOPosicion = 90 * i,
            // Descentrado puro de 0.1 mm en el eje X del análisis.
            DistanciaBordeCercano = 1.0 + 0.1 * Math.Cos(i * Math.PI / 2),
            DistanciaBordeLejano = 2.0 + 0.1 * Math.Cos(i * Math.PI / 2),
            Profundidad = 2.0
        }).ToList()
    };

    [Theory]
    [InlineData(false, Veredicto.Pasa)]
    [InlineData(true, Veredicto.NoPasa)]
    public void Ejemplos_DanElVeredictoAnunciadoYMuestranAjusteXY(bool noPasa, Veredicto esperado)
    {
        var vm = CrearVm();
        (noPasa ? vm.CargarEjemploNoPasaCommand : vm.CargarEjemploCommand).Execute(null);

        Assert.Equal(esperado, vm.Resultados.Veredicto);
        Assert.True(vm.Resultados.AjusteX!.Aplica && vm.Resultados.AjusteY!.Aplica);
        Assert.False(vm.HayCambios);
    }

    [Fact]
    public void Medir_NoSeMarcaCompletoConUnCorteInvalido()
    {
        var vm = CrearVm();
        vm.CargarEjemploCommand.Execute(null);
        Assert.True(vm.MedirCompleto);

        vm.Muestras[2].DistanciaBordeLejano = 0.5;

        Assert.False(vm.MedirCompleto);
    }

    [Fact]
    public void PuntosDiagrama_SemaforoPorCorteConMargenYListaNueva()
    {
        static MuestraViewModel M(int n, double profundidad) => new()
        {
            NumeroMuestra = n, DistanciaBordeCercano = 1, DistanciaBordeLejano = 2, Profundidad = profundidad
        };
        var cortes = new[] { M(1, 2.5), M(2, 2.01), M(3, 1.5), new MuestraViewModel { NumeroMuestra = 4 } };
        var spec = new Especificaciones { ProfundidadMinima = 2.0, MargenRevision = 0.03 };
        var objetivo = new GeometriaObjetivo { ProfundidadObjetivo = 2.0, Espesor = 5.0 };

        var puntos = MainViewModel.ConstruirPuntos(cortes, cortes[1], conDatum: true, spec, objetivo);

        Assert.Equal(new[] { EstadoPunto.Ok, EstadoPunto.Revisar, EstadoPunto.Fuera, EstadoPunto.SinDatos },
            puntos.Select(p => p.Estado));
        Assert.Equal(1.5, puntos[0].Posicion);
        Assert.True(puntos[1].Seleccionado);
        Assert.NotSame(puntos, MainViewModel.ConstruirPuntos(cortes, null, true, spec, objetivo));
        Assert.True(double.IsNaN(MainViewModel.ConstruirPuntos(cortes, null, false, spec, objetivo)[0].Posicion));
    }

    [Theory]
    [InlineData(new double[0], 0)]
    [InlineData(new double[] { 0 }, 180)]
    [InlineData(new double[] { 0, 180 }, 90)]
    [InlineData(new double[] { 0, 90, 180 }, 270)]
    [InlineData(new double[] { 90, 180 }, 315)]
    public void SiguienteAngulo_CaeEnElMayorHueco(double[] angulos, double esperado) =>
        Assert.Equal(esperado, LogicaMuestras.SiguienteAngulo(angulos), 6);

    [Fact]
    public void GenerarCortesYAgregar_RepartenElAngulo()
    {
        var vm = CrearVm();
        vm.GenerarCortesCommand.Execute(4);
        Assert.Equal([0, 90, 180, 270], vm.Muestras.Select(m => m.AnguloOPosicion));
        vm.AgregarMuestraCommand.Execute(null);
        Assert.Equal(45, vm.Muestras[^1].AnguloOPosicion);
        vm.DeshacerMuestrasCommand.Execute(null);
        Assert.Equal(4, vm.Muestras.Count);
    }

    [Fact]
    public void Pegado_AceptaComaOPunto_YReportaLineasOmitidas()
    {
        var (filas, omitidas) = LogicaMuestras.LeerTexto(
            "Ang\tCerca\tLejos\tProf\r\n0\t1,5\t2.5\t3\r\n90;1.4;2.4;3,1;0,2\r\n180;NaN;2;3\r\n");
        Assert.Equal(2, filas.Count);
        Assert.Equal(new FilaPegada(0, 1.5, 2.5, 3, null), filas[0]);
        Assert.Equal(new FilaPegada(90, 1.4, 2.4, 3.1, 0.2), filas[1]);
        Assert.Equal([1, 4], omitidas);
    }

    [Fact]
    public void Pegar_RellenaCortesVaciosDelMismoAngulo()
    {
        var vm = CrearVm();
        vm.GenerarCortesCommand.Execute(4);
        _dialogos.Portapapeles = "90\t1\t2\t3";
        vm.PegarDesdePortapapelesCommand.Execute(null);
        Assert.Equal(4, vm.Muestras.Count);
        Assert.Equal(2, vm.Muestras[1].DistanciaBordeLejano);
    }

    [Fact]
    public void CargarUnEstudio_NoLoMarcaComoModificado_YEditarlo_Si()
    {
        var vm = CrearVm();
        vm.AplicarEstudio(EstudioDePrueba(), null);
        Assert.False(vm.HayCambios);
        Assert.True(vm.ConfirmarDescartarCambios());
        Assert.Equal(0, _dialogos.Preguntas);

        vm.Muestras[0].Profundidad = 2.1;
        Assert.True(vm.HayCambios);
        Assert.False(vm.ConfirmarDescartarCambios()); // el falso responde Cancelar
        Assert.Equal(1, _dialogos.Preguntas);
    }

    [Fact]
    public void Instantanea_ConservaTipoModeloEjesYPerfil()
    {
        var vm = CrearVm();
        var original = EstudioDePrueba();
        original.Ejes = original.Ejes! with { YAntihorario = true };
        vm.AplicarEstudio(original, null);
        var e = EstudioJson.Cargar(EstudioJson.Guardar(vm.ConstruirEstudioActual()));

        Assert.True(vm.EjeYAntihorario);
        Assert.Equal(TipoSoldadura.Circular, e.Tipo);
        Assert.Equal(ModeloReferencia.DosFeatures, e.ModeloReferencia);
        Assert.True(e.TieneMarcaCero);
        Assert.Equal(original.Ejes, e.Ejes);
        Assert.Equal(0.5, e.CoefFocoZ);
        Assert.Equal("Brida", e.PerfilNombre);
        Assert.Equal(4, e.Muestras.Count);
    }

    [Fact]
    public void EstudioAntiguo_RestauraLosValoresPorDefecto()
    {
        var vm = CrearVm();
        vm.AplicarEstudio(EstudioDePrueba(), null);
        var viejo = EstudioDePrueba();
        (viejo.Tipo, viejo.ModeloReferencia, viejo.TieneMarcaCero, viejo.Ejes, viejo.CoefFocoZ) = (null, null, null, null, null);
        vm.AplicarEstudio(viejo, null);

        Assert.Equal(TipoSoldadura.Circular, vm.Tipo);
        Assert.Equal(ModeloReferencia.DatumPlanoExterno, vm.ModeloReferencia);
        Assert.True(vm.TieneMarcaCero);
        Assert.Equal(("X", "Y", "Z", 0.0, false),
            (vm.NombreEjeX, vm.NombreEjeY, vm.NombreEjeZ, vm.AnguloEjesGrados, vm.EjeYAntihorario));
        Assert.Null(vm.CoefFocoZ);
    }

    [Fact]
    public void EspecificacionesNulas_DesactivanElCriterio()
    {
        var vm = CrearVm();
        var e = EstudioDePrueba();
        e.Especificaciones = new Especificaciones { ProfundidadMinima = null, DescentradoMaximo = null, RunoutMaximo = null };
        vm.AplicarEstudio(e, null);

        Assert.False(vm.EvaluarProfundidadMin);
        Assert.False(vm.EvaluarDescentrado);
        Assert.False(vm.EvaluarRunout);
        var spec = vm.ConstruirEstudioActual().Especificaciones;
        Assert.Null(spec.ProfundidadMinima);
        Assert.Null(spec.DescentradoMaximo);
        Assert.Null(spec.RunoutMaximo);
    }

    [Theory]
    [InlineData(false, "+0.100 mm")]
    [InlineData(true, "-0.100 mm")]
    public void Resultados_RotanElAjusteALosEjesDelRobot(bool antihorario, string esperadoY)
    {
        var vm = CrearVm();
        vm.AplicarEstudio(EstudioDePrueba(), null);
        vm.EjeYAntihorario = antihorario;
        vm.AnalizarCommand.Execute(null);
        var r = vm.Resultados;

        Assert.True(r.HayResultados);
        Assert.True(r.AjusteFinoPermitido);
        // Análisis: X = −0.1, Y = 0. Con 90° el vector pasa al eje Y del robot.
        Assert.Equal("J1", r.AjusteX!.Nombre);
        Assert.Equal("0.000 mm", r.AjusteX.Texto);
        Assert.Equal(esperadoY, r.AjusteY!.Texto);
        Assert.NotEmpty(r.Criterios);
        Assert.Contains(r.Metricas, m => m.Etiqueta == "Ovalidad" && m.Valor.StartsWith("no resoluble"));
    }

    [Fact]
    public void SinMarcaDeCero_NoMuestraXY()
    {
        var vm = CrearVm();
        var e = EstudioDePrueba();
        e.TieneMarcaCero = false;
        vm.AplicarEstudio(e, null);

        Assert.False(vm.Resultados.AjusteX!.Aplica);
        Assert.False(vm.Resultados.AjusteY!.Aplica);
        Assert.Contains("marca de 0°", vm.Resultados.MotivoNoAjuste);
    }

    [Fact]
    public void DatosInvalidos_BorranElResultado_YLosVaciosSeExcluyen()
    {
        var vm = CrearVm();
        vm.AplicarEstudio(EstudioDePrueba(), null);
        vm.Muestras.Add(new MuestraViewModel { NumeroMuestra = 5, AnguloOPosicion = 45 });
        vm.AnalizarCommand.Execute(null);
        Assert.Contains(vm.Resultados.Avisos, a => a.Contains("#5"));
        Assert.Equal("5 cortes, 1 incompleto", vm.ResumenMedir);

        vm.Muestras[0].DistanciaBordeLejano = 0.5;
        vm.AnalizarCommand.Execute(null);
        Assert.False(vm.Resultados.HayResultados);
        Assert.False(vm.Resultados.HayResultados);
        Assert.Contains("corte #1", vm.Resultados.MensajeSinResultados);
        Assert.True(vm.Muestras[0].TieneProblema);
    }

    [Fact]
    public void MedirConEscalaSinConfirmar_AvisaEnResultados()
    {
        var vm = CrearVm();
        vm.AplicarEstudio(EstudioDePrueba(), null);
        Assert.False(vm.Visor.EscalaConfirmada);

        vm.Muestras[0].MarcasMedicion = new MarcasMedicion();
        vm.AnalizarCommand.Execute(null);
        Assert.Contains(vm.Resultados.Avisos, a => a.Contains("escala sin confirmar"));
        Assert.True(vm.ConstruirEstudioActual().Muestras[0].EscalaSinConfirmar);
    }

    [Fact]
    public void BorradorAnterior_NoSeSobrescribe()
    {
        string ruta = Path.Combine(_carpeta, "borrador.json");
        File.WriteAllText(ruta, "viejo");
        var vm = CrearVm();
        Assert.True(vm.HayBorrador);

        vm.IdPieza = "B1";
        vm.GuardarBorradorYa();
        Assert.Contains("B1", File.ReadAllText(ruta));
        Assert.Equal("viejo", File.ReadAllText(Directory.GetFiles(_carpeta, "borrador-anterior-*.json").Single()));
    }

    [Fact]
    public void ConfigCorrupta_SeApartaComoBak()
    {
        string ruta = Path.Combine(_carpeta, "config.json");
        File.WriteAllText(ruta, "{ roto");
        ConfiguracionApp.Cargar(ruta);
        Assert.True(File.Exists(ruta + ".bak"));
    }

    private sealed class Origen { public double Valor { get; set; } = 1.5; }

    [Theory]
    [InlineData("2,5", false, 2.5)]
    [InlineData("", true, 1.5)]
    [InlineData("abc", true, 1.5)]
    [InlineData("NaN", true, 1.5)]
    [InlineData("Infinity", true, 1.5)]
    public void Convertidor_TextoInvalido_MuestraError(string texto, bool error, double valor)
    {
        Exception? fallo = null;
        var hilo = new Thread(() =>
        {
            try
            {
                var origen = new Origen();
                var caja = new TextBox();
                caja.SetBinding(TextBox.TextProperty, new Binding(nameof(Origen.Valor))
                {
                    Source = origen, Converter = new DoubleFlexibleConverter(),
                    UpdateSourceTrigger = UpdateSourceTrigger.Explicit
                });
                caja.Text = texto;
                caja.GetBindingExpression(TextBox.TextProperty)!.UpdateSource();
                Assert.Equal(error, Validation.GetHasError(caja));
                Assert.Equal(valor, origen.Valor);
            }
            catch (Exception ex) { fallo = ex; }
        });
        hilo.SetApartmentState(ApartmentState.STA);
        hilo.Start();
        hilo.Join();
        Assert.Null(fallo);
    }

    // ── Herramientas y renombrado ──

    [Fact]
    public async Task Herramientas_NoCambianElEstudioNiElResultado()
    {
        var vm = CrearVm();
        vm.CargarEjemploCommand.Execute(null);
        string antes = EstudioJson.Guardar(vm.ConstruirEstudioActual());
        string resultado = vm.Resultado;

        vm.PaginaActual = Pagina.Herramientas;
        var h = vm.Herramientas;
        h.Inclinacion.TamanoReal = "0,9";
        h.Inclinacion.TamanoMedido = "1";
        h.Estimar.Actualizar();
        h.Estimar.Entrada = "45";
        await h.Capacidad.CalcularAsync();
        await h.Comparar.CompararAsync();

        Assert.NotEmpty(h.Inclinacion.Filas);
        Assert.Contains("estimado", h.Estimar.Posicion);
        Assert.Equal(24, h.Estimar.Filas.Count);
        Assert.Equal(antes, EstudioJson.Guardar(vm.ConstruirEstudioActual()));
        Assert.Equal(resultado, vm.Resultado);
        Assert.False(vm.HayCambios);
    }

    [Fact]
    public void RenombrarEstudioAbierto_RechazaConCambiosYActualizaLaCarpeta()
    {
        var vm = CrearVm();
        string raiz = Path.Combine(_carpeta, "historial");
        var repo = new EstudioRepositorio();
        string carpeta = repo.Guardar(raiz, EstudioDePrueba());
        vm.RaizHistorial = raiz;
        // Sin Dispatcher el refresco asíncrono cambiaría de hilo: la fila se agrega a mano.
        vm.Historial.Add(repo.Listar(raiz).Single());
        vm.HistorialSeleccionado = vm.Historial.Single();
        vm.AbrirEstudioCommand.Execute(null);

        vm.EmpezarRenombrarCommand.Execute(null);
        vm.RenombrarId = "B7";
        vm.ZonaPieza = "cambio";
        vm.ConfirmarRenombrarCommand.Execute(null);
        Assert.NotEmpty(vm.RenombrarError);
        Assert.True(Directory.Exists(carpeta));

        vm.ZonaPieza = "";
        _dialogos.Respuesta = RespuestaDialogo.Si;
        Assert.True(vm.ConfirmarDescartarCambios()); // guarda en este mismo hilo
        vm.EmpezarRenombrarCommand.Execute(null);
        vm.RenombrarId = "B7";
        vm.ConfirmarRenombrarCommand.Execute(null);

        Assert.Equal("", vm.RenombrarError);
        Assert.Equal("B7", vm.IdPieza);
        Assert.Equal(Path.Combine(raiz, "B7", "Puesta3_2026-01-02"), vm.CarpetaActual);
        Assert.False(vm.HayCambios);
        // El historial se relee en segundo plano: esperar antes de borrar la carpeta temporal.
        Assert.True(SpinWait.SpinUntil(() => !vm.CargandoHistorial, TimeSpan.FromSeconds(10)));
    }

    [Fact]
    public void TamanoTexto_SeGuardaYVuelveANormal()
    {
        var vm = CrearVm();
        vm.CambiarTamanoTextoCommand.Execute(null);
        Assert.Equal(1.15, CrearVm().EscalaTexto);
        vm.CambiarTamanoTextoCommand.Execute(null);
        vm.CambiarTamanoTextoCommand.Execute(null);
        Assert.Equal(1.0, vm.EscalaTexto);
    }
}
