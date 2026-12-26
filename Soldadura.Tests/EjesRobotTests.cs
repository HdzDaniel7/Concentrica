using Soldadura.Core.Modelo;

namespace Soldadura.Tests;

public class EjesRobotTests
{
    [Theory]
    [InlineData(0, false, 0.1, 0.2)]
    [InlineData(0, true, 0.1, -0.2)]
    [InlineData(90, false, 0.2, -0.1)]
    [InlineData(90, true, 0.2, 0.1)]
    public void AEjesRobot_AplicaGiroYSentidoDeY(double angulo, bool antihorario, double x, double y)
    {
        var (rx, ry) = new EjesRobot { AnguloGrados = angulo, YAntihorario = antihorario }.AEjesRobot(0.1, 0.2);

        Assert.Equal(x, rx, 9);
        Assert.Equal(y, ry, 9);
    }
}
