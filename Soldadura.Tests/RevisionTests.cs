using System.Globalization;
using Soldadura.Core.Analisis;
using Soldadura.Core.Modelo;
using Soldadura.Core.Normas;
using Soldadura.Core.Persistencia;

namespace Soldadura.Tests;

/// <summary>Casos límite del motor y las normas.</summary>
public class RevisionMotorTests
{
    private static Estudio Circular(params (double Angulo, double Posicion)[] cortes)
    {
        var e = new Estudio { IdPieza = "R", NumeroPuesta = 1 };
        for (int i = 0; i < cortes.Length; i++)
            e.Muestras.Add(DatosSinteticos.Muestra(i + 1, cortes[i].Angulo, cortes[i].Posicion, 1.0, 1.0));
        return e;
    }

    private static Estudio Lineal(params (double X, double Posicion)[] cortes)
    {
        var e = Circular(cortes);
        e.Tipo = TipoSoldadura.Lineal;
        return e;
    }

    private static ResultadoNormas Evaluar(Especificaciones spec, Estudio e, ResultadoAnalisis a) =>
        MotorNormas.Evaluar(ReglasDeEspecificaciones.Construir(spec), spec.Nivel,
            new GeometriaObjetivo { ProfundidadObjetivo = 1.0, Espesor = 3.0 }, a, a.CalidadGlobal, e.Muestras);

    private static Especificaciones Vacia() => new() { DescentradoMaximo = null, RunoutMaximo = null };

    [Fact]
    public void FraccionCorregible_CuentaElResiduoDelAjuste()
    {
        var e = Circular((0, 5.5), (90, 4.5), (180, 5.5), (270, 4.5));
        var r = MotorAnalisis.Analizar(e, e.ConstruirPerfil());

        Assert.Equal(0.0, r.Radial!.FraccionCorregible, 9);
        Assert.True(r.Recomendacion.SoloMecanico);
    }

    [Fact]
    public void AjusteExacto_AvisaSinGradosDeLibertad()
    {
        var e = Circular((0, 5.3), (120, 4.9), (240, 4.8));
        var r = MotorAnalisis.Analizar(e, e.ConstruirPerfil());

        Assert.Contains(r.Avisos, a => a.Contains("Ajuste exacto") && a.Contains("4 cortes"));
    }

    [Fact]
    public void AngulosRepetidos_NoCuentanParaLaResolucion()
    {
        Assert.Equal(2, AjustadorArmonico.ContarAngulosDistintos([0, 360, -360, 90, 450]));
        Assert.Equal(1, AjustadorArmonico.ContarAngulosDistintos([0, 359.9999999]));
        Assert.Empty(AjustadorArmonico.Ajustar([0, 0, 180, 180], [1, 2, 3, 4], 1).Armonicos);
    }

    [Fact]
    public void MenosDeTresAngulos_CentradoNoResuelto_YNoPasa_ARevisar()
    {
        var e = Circular((0, 5.5), (180, 4.5), (360, 5.5));
        var r = MotorAnalisis.Analizar(e, e.ConstruirPerfil());

        Assert.True(r.CentradoNoResuelto);
        Assert.Null(r.Radial);
        Assert.Contains(r.Avisos, a => a.Contains("al menos 3 cortes"));
        Assert.DoesNotContain("corregible", r.Recomendacion.Mensaje);

        var spec = new Especificaciones { ProfundidadMinima = 0.5 };
        var v = Evaluar(spec, e, r);
        Assert.Equal(Veredicto.Revisar, v.VeredictoGlobal);
        Assert.Equal(2, v.ReglasNoEvaluadas.Count); // descentrado y runout
    }

    [Fact]
    public void Lineal_UnaSolaPosicion_PendienteCeroSinNaN()
    {
        var e = Lineal((0.1, 2.0), (0.1, 2.2), (0.1, 2.4));
        var r = MotorAnalisis.Analizar(e, e.ConstruirPerfil());

        Assert.Equal(0.0, r.Lineal!.Pendiente);
        Assert.Equal(2.2, r.Lineal.Ordenada, 9);
        Assert.Contains(r.Avisos, a => a.Contains("2 posiciones distintas"));
    }

    [Fact]
    public void Tendencia_CasiPlana_NoProyectaCruce()
    {
        ResultadoAnalisis R(double runout)
        {
            var e = Circular((0, 5 + runout), (120, 5), (240, 5));
            return MotorAnalisis.Analizar(e, e.ConstruirPerfil());
        }

        var t = MotorTendencia.Analizar(
            [(1, DateTime.Today, R(0.1)), (2, DateTime.Today, R(0.1 + 1e-12))], 0.3);

        Assert.Null(t.PuestaCruceLimite);
        Assert.Contains("plana", t.Mensaje);
    }

    [Fact]
    public void Aprendizaje_DosPuntos_EsPreliminarSinR2()
    {
        var r = MotorAprendizajeFoco.Aprender([(1, 0.0, 1.0), (2, 1.0, 1.5)]);

        Assert.Equal(0.5, r.CoefFocoZ!.Value, 9);
        Assert.Null(r.R2);
        Assert.Contains("PRELIMINAR", r.Mensaje);
    }

    [Fact]
    public void EjesRobot_RotaElVector()
    {
        var (x, y) = new EjesRobot { AnguloGrados = 90 }.AEjesRobot(1.0, 2.0);
        Assert.Equal(2.0, x, 9);
        Assert.Equal(-1.0, y, 9);
    }

    [Fact]
    public void Snapshot_RoundTrip_Y_DefectosEnArchivosViejos()
    {
        var e = Circular((0, 5));
        e.Tipo = TipoSoldadura.Lineal;
        e.ModeloReferencia = ModeloReferencia.SoloCordon;
        e.TieneMarcaCero = false;
        e.Ejes = new EjesRobot { NombreX = "J1", AnguloGrados = 30 };
        e.CoefFocoZ = 0.7;

        var cargado = EstudioJson.Cargar(EstudioJson.Guardar(e));
        var p = cargado.ConstruirPerfil();
        Assert.Equal(e.Ejes, cargado.Ejes);
        Assert.Equal(TipoSoldadura.Lineal, p.Tipo);
        Assert.Equal(ModeloReferencia.SoloCordon, p.ModeloReferencia);
        Assert.False(p.ConfigMuestreo.TieneMarcaCero);
        Assert.Equal(0.7, p.CoefFocoZ);

        var viejo = EstudioJson.Cargar("""{"idPieza":"A","muestras":null,"especificaciones":null}""");
        var pv = viejo.ConstruirPerfil();
        Assert.Empty(viejo.Muestras);
        Assert.NotNull(viejo.Especificaciones);
        Assert.Null(viejo.Ejes);
        Assert.Equal(TipoSoldadura.Circular, pv.Tipo);
        Assert.Equal(ModeloReferencia.DatumPlanoExterno, pv.ModeloReferencia);
        Assert.True(pv.ConfigMuestreo.TieneMarcaCero);
        Assert.Equal(3.0, pv.GeometriaObjetivo.Espesor);
    }

    [Theory]
    [InlineData(1.0, 2.0, TipoLimite.Minimo, 2.0)]
    [InlineData(0.0, 1.0, TipoLimite.Minimo, double.PositiveInfinity)]
    [InlineData(0.0, 0.0, TipoLimite.Maximo, 0.0)]
    [InlineData(0.1, 0.0, TipoLimite.Maximo, double.PositiveInfinity)]
    public void Severidad_SegunTipoDeLimite(double valor, double limite, TipoLimite tipo, double esperada)
    {
        Assert.Equal(esperada, ResultadoRegla.CalcularSeveridad(valor, limite, tipo));
    }

    [Fact]
    public void MuestraCritica_ConEspecificacionesDeUsuario()
    {
        var e = Circular((0, 5), (90, 5), (180, 5), (270, 5));
        e.Muestras[2].Profundidad = 0.4;
        e.Muestras[1].ExcesoCordon = 0.1;
        var spec = Vacia();
        spec.ProfundidadMinima = 0.8;
        spec.ProfundidadMaxima = 1.5;
        spec.ExcesoCordonMaximo = 0.3;

        var v = Evaluar(spec, e, MotorAnalisis.Analizar(e, e.ConstruirPerfil()));

        Assert.Equal(3, v.MuestraMasCritica!.NumeroMuestra);
        Assert.Equal(MedidaEvaluada.ProfundidadMinima, v.MuestraMasCritica.Medida);
        Assert.Equal(2.0, v.MuestraMasCritica.Severidad, 9);
    }

    [Fact]
    public void ReglaMasCritica_PrimeroElPeorVeredicto()
    {
        ResultadoRegla R(double valor, Veredicto veredicto) =>
            new(new ReglaNorma(), valor, 1.0, veredicto, 0);
        var peor = R(0.5, Veredicto.NoPasa);
        var v = new ResultadoNormas("x", "1", true, Veredicto.NoPasa, [R(0.9, Veredicto.Pasa), peor]);

        Assert.Same(peor, v.ReglaMasCritica);
    }
}

/// <summary>Persistencia y reporte.</summary>
public class RevisionPersistenciaTests : IDisposable
{
    private readonly string _raiz = Path.Combine(Path.GetTempPath(), "sold-rev-" + Guid.NewGuid().ToString("N"));
    private readonly EstudioRepositorio _repo = new();

    public RevisionPersistenciaTests() => Directory.CreateDirectory(_raiz);

    public void Dispose()
    {
        if (Directory.Exists(_raiz)) Directory.Delete(_raiz, recursive: true);
    }

    private static Estudio Estudio(int puesta = 1)
    {
        var e = new Estudio { IdPieza = "P", NumeroPuesta = puesta, Fecha = new DateTime(2026, 6, 14) };
        e.Muestras.Add(DatosSinteticos.Muestra(1, 0, 5, 1, 1));
        e.Muestras.Add(DatosSinteticos.Muestra(2, 90, 5, 1, 1));
        return e;
    }

    private string Archivo(string subcarpeta, byte contenido)
    {
        string dir = Path.Combine(_raiz, subcarpeta);
        Directory.CreateDirectory(dir);
        string ruta = Path.Combine(dir, "foto.png");
        File.WriteAllBytes(ruta, [contenido, 2, 3]);
        return ruta;
    }

    [Fact]
    public void ArchivoSeguro_SobrescribeSinDejarTemporales()
    {
        string ruta = Path.Combine(_raiz, "a.txt");
        ArchivoSeguro.EscribirTexto(ruta, "uno");
        ArchivoSeguro.EscribirTexto(ruta, "dos");

        Assert.Equal("dos", File.ReadAllText(ruta));
        Assert.Single(Directory.GetFiles(_raiz));
    }

    [Theory]
    [InlineData(".", "_")]
    [InlineData("..", "_")]
    [InlineData("pieza. .", "pieza")]
    [InlineData("CON", "_CON")]
    [InlineData("lpt9.txt", "_lpt9.txt")]
    [InlineData("CONO", "CONO")]
    public void Sanear_NombresPeligrosos(string entrada, string esperado) =>
        Assert.Equal(esperado, EstudioRepositorio.Sanear(entrada));

    [Fact]
    public void Imagenes_MismoNombreDistintoContenido_NoSePisan()
    {
        var e = Estudio();
        e.Muestras[0].RutaImagen = Archivo("a", 1);
        e.Muestras[1].RutaImagen = Archivo("b", 9);
        string origen2 = e.Muestras[1].RutaImagen!;

        _repo.Guardar(_raiz, e);
        Assert.Equal(Path.Combine("imagenes", "foto.png"), e.Muestras[0].RutaImagen);
        Assert.Equal(Path.Combine("imagenes", "foto_2.png"), e.Muestras[1].RutaImagen);

        e.Muestras[1].RutaImagen = origen2; // la misma fuente otra vez reutiliza
        string carpeta = _repo.Guardar(_raiz, e);
        Assert.Equal(Path.Combine("imagenes", "foto_2.png"), e.Muestras[1].RutaImagen);
        Assert.Equal(2, Directory.GetFiles(Path.Combine(carpeta, "imagenes")).Length);
    }

    [Fact]
    public void CambiarPuesta_CopiaImagenesYOverlays_YFaltanteNoLanza()
    {
        var e = Estudio();
        e.Muestras[0].RutaImagen = Archivo("a", 1);
        e.Muestras[1].RutaImagen = Path.Combine(_raiz, "no-existe.png");
        string primera = _repo.Guardar(_raiz, e);
        File.WriteAllBytes(Path.Combine(primera, "overlays", "m1.png"), [7]);
        e.Muestras[0].RutaOverlay = Path.Combine("overlays", "m1.png");
        e.Muestras[1].RutaOverlay = Path.Combine("overlays", "perdido.png");

        e.NumeroPuesta = 2;
        string segunda = _repo.Guardar(_raiz, e);

        Assert.NotEqual(primera, segunda);
        Assert.True(File.Exists(Path.Combine(segunda, e.Muestras[0].RutaImagen!)));
        Assert.True(File.Exists(Path.Combine(segunda, e.Muestras[0].RutaOverlay!)));
    }

    [Fact]
    public void ExisteOtroEstudio_Y_SiguientePuesta()
    {
        Assert.Equal(1, _repo.SiguientePuesta(_raiz, "P"));
        string carpeta = _repo.Guardar(_raiz, Estudio(4));

        Assert.Equal(5, _repo.SiguientePuesta(_raiz, "P"));
        Assert.True(_repo.ExisteOtroEstudio(_raiz, Estudio(4), null));
        Assert.False(_repo.ExisteOtroEstudio(_raiz, Estudio(4), carpeta.ToUpperInvariant() + "\\"));
        Assert.False(_repo.ExisteOtroEstudio(_raiz, Estudio(5), null));
    }

    [Fact]
    public void Listar_EstudiosMalos_NoRompen_YLaCacheSeInvalida()
    {
        var e = Estudio();
        string carpeta = _repo.Guardar(_raiz, e);
        string[] malos = ["null", "[1]", """{"numeroPuesta":"x"}"""];
        for (int i = 0; i < malos.Length; i++)
        {
            string dir = Path.Combine(_raiz, "M", $"Puesta{i}_x");
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, "datos.json"), malos[i]);
        }

        var resumen = Assert.Single(_repo.Listar(_raiz));
        Assert.Equal(2, resumen.NumeroMuestras);
        Assert.Equal(e.Fecha, resumen.Fecha);
        Assert.Equal(3, _repo.CarpetasIlegibles.Count);
        Assert.Same(resumen, _repo.Listar(_raiz)[0]);

        e.ZonaPieza = "Nueva";
        _repo.ActualizarDatos(carpeta, e);
        Assert.Equal("Nueva", _repo.Listar(_raiz)[0].ZonaPieza);
    }

    [Fact]
    public void Perfiles_ConElMismoSlug_NoSeSobrescriben()
    {
        var repo = new PerfilRepositorio();
        repo.Guardar(_raiz, new PlantillaPerfil { Nombre = "Plano:A", Descripcion = "1" });
        repo.Guardar(_raiz, new PlantillaPerfil { Nombre = "Plano_A", Descripcion = "2" });

        Assert.Equal(2, repo.Listar(_raiz).Count);
        Assert.Equal("1", repo.Cargar(_raiz, "Plano:A").Descripcion);
        Assert.Equal("2", repo.Cargar(_raiz, "Plano_A").Descripcion);
        repo.Eliminar(_raiz, "Plano_A");
        Assert.Equal(["Plano:A"], repo.Listar(_raiz));
    }

    [Fact]
    public void NombreCarpeta_NoDependeDeLaCultura()
    {
        var anterior = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("th-TH"); // calendario budista
            Assert.Equal("Puesta1_2026-06-14", Estudio().NombreCarpetaSugerido);
        }
        finally { CultureInfo.CurrentCulture = anterior; }
    }

    [Fact]
    public void Reporte_CasosDegradados_SeGenera()
    {
        var e = Estudio(); // 2 ángulos: centrado no resuelto, reglas sin evaluar
        e.Ejes = new EjesRobot { NombreX = "J1", AnguloGrados = 45 };
        e.Muestras[0].RutaOverlay = "roto.png";
        File.WriteAllText(Path.Combine(_raiz, "roto.png"), "no es una imagen");
        var analisis = MotorAnalisis.Analizar(e, e.ConstruirPerfil());
        var veredicto = MotorNormas.Evaluar(
            ReglasDeEspecificaciones.Construir(new Especificaciones { ProfundidadMinima = 0.5 }),
            NivelNorma.B, e.ConstruirPerfil().GeometriaObjetivo, analisis, analisis.CalidadGlobal, e.Muestras);
        e.Especificaciones = null!;
        string pdf = Path.Combine(_raiz, "r.pdf");

        ReportePdf.Generar(pdf, e, analisis, veredicto, true, _raiz, [1, 2, 3]);

        Assert.True(new FileInfo(pdf).Length > 1000);
    }
}
