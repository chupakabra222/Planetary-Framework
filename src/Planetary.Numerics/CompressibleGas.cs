namespace Planetary.Numerics;

// Conservative ideal-gas Euler flux kernel in a local orthonormal tangent frame.
// Units: kg/m³, kg/(m² s), J/m³. Rusanov is first-order/dissipative, not a turbulence model.
public readonly record struct GasState(double Density, double MomentumX, double MomentumY, double Energy)
{
    public static GasState operator +(GasState a, GasState b) => new(a.Density+b.Density,a.MomentumX+b.MomentumX,a.MomentumY+b.MomentumY,a.Energy+b.Energy);
    public static GasState operator -(GasState a, GasState b) => new(a.Density-b.Density,a.MomentumX-b.MomentumX,a.MomentumY-b.MomentumY,a.Energy-b.Energy);
    public static GasState operator *(GasState a,double k) => new(a.Density*k,a.MomentumX*k,a.MomentumY*k,a.Energy*k);
}

public static class CompressibleGas
{
    public static double Pressure(GasState state, double gamma = 1.4)
    {
        if (!double.IsFinite(gamma) || gamma <= 1 || gamma > 2 || !double.IsFinite(state.Density) || state.Density <= 0 ||
            !double.IsFinite(state.MomentumX) || !double.IsFinite(state.MomentumY) || !double.IsFinite(state.Energy))
            throw new ArgumentException("Invalid ideal-gas state.");
        double pressure = (gamma-1)*(state.Energy-(state.MomentumX*state.MomentumX+state.MomentumY*state.MomentumY)/(2*state.Density));
        if (!double.IsFinite(pressure) || pressure <= 0) throw new ArgumentException("Nonpositive ideal-gas internal energy.");
        return pressure;
    }
    public static GasState FromPrimitive(double density,double vx,double vy,double pressure,double gamma=1.4)
    {
        var state=new GasState(density,density*vx,density*vy,pressure/(gamma-1)+.5*density*(vx*vx+vy*vy));
        _=Pressure(state,gamma); return state;
    }
    public static GasState Flux(GasState state,double nx,double ny,double gamma=1.4)
    {
        ValidateNormal(nx,ny);
        double pressure=Pressure(state,gamma), velocity=(state.MomentumX*nx+state.MomentumY*ny)/state.Density;
        return new(state.Density*velocity,state.MomentumX*velocity+pressure*nx,
            state.MomentumY*velocity+pressure*ny,(state.Energy+pressure)*velocity);
    }
    public static double SignalSpeed(GasState state,double nx,double ny,double gamma=1.4)
    {
        ValidateNormal(nx,ny);
        return Math.Abs((state.MomentumX*nx+state.MomentumY*ny)/state.Density)+Math.Sqrt(gamma*Pressure(state,gamma)/state.Density);
    }
    public static GasState Rusanov(GasState left,GasState right,double nx,double ny,double gamma=1.4)
    {
        double speed=Math.Max(SignalSpeed(left,nx,ny,gamma),SignalSpeed(right,nx,ny,gamma));
        return (Flux(left,nx,ny,gamma)+Flux(right,nx,ny,gamma))*.5-(right-left)*(.5*speed);
    }
    private static void ValidateNormal(double nx,double ny)
    {
        if (!double.IsFinite(nx) || !double.IsFinite(ny) || Math.Abs(nx*nx+ny*ny-1)>1e-12)
            throw new ArgumentException("Flux normal must be a unit vector.");
    }
}
