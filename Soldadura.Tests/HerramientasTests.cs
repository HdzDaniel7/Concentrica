using Soldadura.Core.Herramientas;
using Soldadura.Core.Modelo;
using Soldadura.Core.Persistencia;

namespace Soldadura.Tests;

public sealed class HerramientasTests : IDisposable
{
    private readonly string _raiz = Directory.CreateTempSubdirectory("sold-herr-").FullName;
    private readonly EstudioRepositorio _repo = new();

    public void Dispose()
    {
        foreach (var f in Directory.EnumerateFiles(_raiz, "*", SearchOption.AllDirectories))
            File.SetAttributes(f, FileAttributes.Normal);
        Directory.Delete(_raiz, recursive: true);
    }

    private static Estudio Estudio(double descentrado = 0.1, double profundidad = 1.0, string pieza = "A1", int puesta = 1,
        TipoSoldadura tipo = TipoSoldadura.Circular, params double[] angulos)
    {
        if (angulos.Length == 0) angulos = [0, 90, 180, 270];
        return new Estudio
        {
            IdPieza = pieza, NumeroPuesta = puesta, Fecha = new DateTime(2026, 3, 4), Tipo = tipo,
            Objetivo = new GeometriaObjetivo { ProfundidadObjetivo = 1.0, Espesor = 3.0 },
            Muestras = angulos.Select((a, i) =>
            {
                double r = 5 + descentrado * Math.Cos(a * Math.PI / 180);
                return new Muestra
                {
                    NumeroMuestra = i + 1, AnguloOPosicion = a,
                    DistanciaBordeCercano = r - 0.5, DistanciaBordeLejano = r + 0.5, Profundidad = profundidad
                };
            }).ToList()
        };
    }

    private static EstudioAnalizado Analizado(Estudio e) => EstudioAnalizado.Calcular(e)!;

    // ── Comparar ──

    [Fact]
    public void Comparar_MenorDescentradoYPenetracionMasCercaDelObjetivoMejoran()
    {
        var actual = Analizado(Estudio(descentrado: 0.05, profundidad: 0.98));
        var otra = Analizado(Estudio(descentrado: 0.25, profundidad: 1.20));

        var filas = ComparadorPuestas.Comparar(actual, otra).ToDictionary(f => f.Nombre);

        Assert.Equal(Cambio.Mejoro, filas["Descentrado"].Cambio);
        Assert.Equal(-0.2, filas["Descentrado"].Diferencia!.Value, 6);
        Assert.Equal(Cambio.Mejoro, filas["Penetración media"].Cambio);
        Assert.Equal(Cambio.Igual, filas["Ancho de cordón"].Cambio);
        Assert.Equal(Cambio.Mejoro, ComparadorPuestas.CompararVeredicto(actual, otra));
    }

    [Fact]
    public void Comparar_Lineal_UsaDesplazamientoYDeriva()
    {
        var e = Estudio(tipo: TipoSoldadura.Lineal, angulos: [0, 10, 20]);
        var nombres = ComparadorPuestas.Comparar(Analizado(e), Analizado(e)).Select(f => f.Nombre).ToList();
        Assert.Contains("Desplazamiento medio", nombres);
        Assert.DoesNotContain("Runout", nombres);
    }

    // ── Capacidad ──

    [Fact]
    public void Capacidad_DosLimites_CalculaCpYCpk()
    {
        // media 1.1, sigma muestral 0.1
        var r = CapacidadProceso.Calcular([1.0, 1.1, 1.2], 0.8, 1.6);
        Assert.Equal(0.8 / 0.6, r.Cp!.Value, 6);
        Assert.Equal(1.0, r.Cpk!.Value, 2);
        Assert.Equal("Justo", r.Clasificacion);
        Assert.True(r.Orientativo);
    }

    [Fact]
    public void Capacidad_UnSoloLimite_SinCp()
    {
        var r = CapacidadProceso.Calcular([1.0, 1.1, 1.2], 0.5, null);
        Assert.Null(r.Cp);
        Assert.Equal(2.0, r.Cpk!.Value, 2);
        Assert.Equal("Capaz", r.Clasificacion);
    }

    [Theory]
    [InlineData(new double[] { 1.0 }, 0.8, 1.2)]
    [InlineData(new double[] { 1.1, 1.1, 1.1 }, 0.8, 1.2)]
    [InlineData(new double[] { 1.0, 1.1 }, null, null)]
    [InlineData(new double[] { 1.0, 1.1 }, 1.2, 0.8)]
    public void Capacidad_SinDatosSuficientes_DevuelveNullConExplicacion(double[] valores, double? min, double? max)
    {
        var r = CapacidadProceso.Calcular(valores, min, max);
        Assert.Null(r.Cpk);
        Assert.Null(r.Cp);
        Assert.NotEmpty(r.Explicacion);
    }

    // ── Inclinación ──

    [Fact]
    public void Inclinacion_RecuperaElAngulo()
    {
        var r = CorreccionInclinacion.Calcular(Math.Cos(20 * Math.PI / 180), 1.0);
        Assert.True(r.Valido);
        Assert.Equal(20, r.ThetaGrados, 6);
        Assert.Equal(2 * r.Factor, r.Corregir(2), 9);
    }

    [Theory]
    [InlineData(1.1, 1.0)]
    [InlineData(0, 1.0)]
    [InlineData(1.0, -1)]
    public void Inclinacion_Invalida(double real, double medido)
    {
        var r = CorreccionInclinacion.Calcular(real, medido);
        Assert.False(r.Valido);
        Assert.NotEmpty(r.Explicacion);
    }

    // ── Estimar entre cortes ──

    [Fact]
    public void Estimar_Circular_UsaElAjusteEnRadianes()
    {
        var est = new EstimadorEntreCortes(Analizado(Estudio(descentrado: 0.2)));
        var e = est.Estimar(60);
        Assert.Equal(5 + 0.2 * 0.5, e.PosicionCentral!.Value, 6);
        Assert.Equal(1.0, e.Profundidad!.Value, 6);
        Assert.Equal(24, est.Lista().Count);
    }

    [Fact]
    public void Estimar_CortesDesiguales_ProfundidadSinSesgo()
    {
        var estudio = Estudio(angulos: [0, 30, 60]);
        foreach (var m in estudio.Muestras) m.Profundidad = 1 + 0.1 * Math.Cos(m.AnguloOPosicion * Math.PI / 180);

        var e = new EstimadorEntreCortes(Analizado(estudio)).Estimar(180);

        Assert.Equal(0.9, e.Profundidad!.Value, 6);
    }

    [Fact]
    public void Estimar_DosAngulos_NoEstima()
    {
        var est = new EstimadorEntreCortes(Analizado(Estudio(angulos: [0, 180])));
        Assert.Null(est.Estimar(90).Profundidad);
        Assert.Null(est.Estimar(90).PosicionCentral);
        Assert.NotEmpty(est.AvisoProfundidad);
        Assert.False(est.HayDatos);
    }

    [Fact]
    public void Estimar_Lineal_AvisaExtrapolacion()
    {
        var est = new EstimadorEntreCortes(Analizado(Estudio(tipo: TipoSoldadura.Lineal, angulos: [10, 20])));
        Assert.False(est.Estimar(15).Extrapolado);
        Assert.True(est.Estimar(25).Extrapolado);
        Assert.NotNull(est.Estimar(25).Profundidad);
    }

    // ── Renombrar estudio ──

    [Fact]
    public void Renombrar_MueveCarpetaYActualizaDatos()
    {
        var e = Estudio();
        string origen = _repo.Guardar(_raiz, e);
        File.WriteAllText(Path.Combine(origen, "imagenes", "a.png"), "x");

        string nueva = _repo.Renombrar(_raiz, origen, "B2", 5, new DateTime(2026, 5, 6));

        Assert.Equal(Path.Combine(_raiz, "B2", "Puesta5_2026-05-06"), nueva);
        Assert.True(File.Exists(Path.Combine(nueva, "imagenes", "a.png")));
        Assert.False(Directory.Exists(Path.Combine(_raiz, "A1")));
        var leido = _repo.Cargar(nueva);
        Assert.Equal(("B2", 5), (leido.IdPieza, leido.NumeroPuesta));
        Assert.Contains("Puesta5_2026-05-06", File.ReadAllText(Path.Combine(nueva, "datos.json")));
    }

    [Fact]
    public void Renombrar_ConservaLaCarpetaDePiezaSiTieneOtrosEstudios()
    {
        string uno = _repo.Guardar(_raiz, Estudio(puesta: 1));
        _repo.Guardar(_raiz, Estudio(puesta: 2));

        _repo.Renombrar(_raiz, uno, "B2", 1, new DateTime(2026, 3, 4));

        Assert.True(Directory.Exists(Path.Combine(_raiz, "A1", "Puesta2_2026-03-04")));
    }

    [Fact]
    public void Renombrar_RechazaDestinoExistente()
    {
        string uno = _repo.Guardar(_raiz, Estudio(puesta: 1));
        string dos = _repo.Guardar(_raiz, Estudio(puesta: 2));
        string antes = File.ReadAllText(Path.Combine(uno, "datos.json"));

        Assert.Throws<InvalidOperationException>(() => _repo.Renombrar(_raiz, uno, "A1", 2, new DateTime(2026, 3, 4)));
        // Misma puesta con otra fecha también se rechaza.
        Assert.Throws<InvalidOperationException>(() => _repo.Renombrar(_raiz, uno, "A1", 2, new DateTime(2026, 9, 9)));

        Assert.Equal(antes, File.ReadAllText(Path.Combine(uno, "datos.json")));
        Assert.True(Directory.Exists(dos));
    }

    [Fact]
    public void Renombrar_SiFallaLaEscritura_DejaElOriginalIntacto()
    {
        string origen = _repo.Guardar(_raiz, Estudio());
        string datos = Path.Combine(origen, "datos.json");
        string antes = File.ReadAllText(datos);
        File.SetAttributes(datos, FileAttributes.ReadOnly);

        Assert.ThrowsAny<Exception>(() => _repo.Renombrar(_raiz, origen, "B2", 1, new DateTime(2026, 3, 4)));

        Assert.Equal(antes, File.ReadAllText(datos));
        Assert.False(Directory.Exists(Path.Combine(_raiz, "B2")));
        Assert.Single(Directory.GetFiles(origen));
    }

    [Fact]
    public void Renombrar_NoTocaCarpetasFueraDeLaRaiz()
    {
        string origen = _repo.Guardar(_raiz, Estudio());
        string otraRaiz = Path.Combine(_raiz, "otra");

        Assert.Throws<ArgumentException>(() => _repo.Renombrar(otraRaiz, origen, "B2", 1, DateTime.Today));
        // Un Id con ".." queda saneado dentro de la raíz.
        string nueva = _repo.Renombrar(_raiz, origen, "..", 1, DateTime.Today);
        Assert.StartsWith(Path.Combine(_raiz, "_"), nueva);
    }

    // ── Renombrar plantilla ──

    [Fact]
    public void RenombrarPlantilla_CambiaNombreYRechazaDuplicados()
    {
        var repo = new PerfilRepositorio();
        repo.Guardar(_raiz, new PlantillaPerfil { Nombre = "Brida", Descripcion = "d" });
        repo.Guardar(_raiz, new PlantillaPerfil { Nombre = "Tapa" });

        Assert.Throws<InvalidOperationException>(() => repo.Renombrar(_raiz, "Brida", "tapa"));
        repo.Renombrar(_raiz, "Brida", "Brida rev2");

        Assert.Equal(["Brida rev2", "Tapa"], repo.Listar(_raiz));
        Assert.Equal("d", repo.Cargar(_raiz, "Brida rev2").Descripcion);

        // Solo cambiar mayúsculas no pierde el archivo.
        repo.Renombrar(_raiz, "Tapa", "TAPA");
        Assert.Contains("TAPA", repo.Listar(_raiz));
    }
}
