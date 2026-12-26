namespace Planetary.Numerics;

// Periodic planar validation ONLY. Not the spherical atmosphere or a climate replacement.
// Explicit paired face fluxes conserve mass, both momenta and total energy.
public sealed class CartesianGasBenchmark
{
    public int Width { get; }
    public int Height { get; }
    public double Dx { get; }
    public double Dy { get; }
    public double Gamma { get; }
    public GasState[] State { get; }
    public double Seconds { get; private set; }
    private readonly GasState[] changes, next;
    public CartesianGasBenchmark(int width,int height,double dx,double dy,Func<int,int,GasState> initial,double gamma=1.4)
    {
        if (width<4 || width>512 || height<4 || height>512 || !double.IsFinite(dx) || dx<=0 || !double.IsFinite(dy) || dy<=0)
            throw new ArgumentOutOfRangeException(nameof(width));
        ArgumentNullException.ThrowIfNull(initial);
        Width=width;Height=height;Dx=dx;Dy=dy;Gamma=gamma;
        State=new GasState[width*height]; changes=new GasState[State.Length];next=new GasState[State.Length];
        for(int y=0;y<height;y++)for(int x=0;x<width;x++) { var s=initial(x,y);_=CompressibleGas.Pressure(s,gamma);State[y*width+x]=s; }
    }
    public int Advance(double seconds)
    {
        if(!double.IsFinite(seconds)||seconds<=0||seconds>86400)throw new ArgumentOutOfRangeException(nameof(seconds));
        double remaining=seconds;int steps=0;
        while(remaining>0)
        {
            double maximum=0;
            foreach(var s in State)maximum=Math.Max(maximum,CompressibleGas.SignalSpeed(s,1,0,Gamma)/Dx+CompressibleGas.SignalSpeed(s,0,1,Gamma)/Dy);
            double dt=Math.Min(remaining,.4/maximum);
            if(!double.IsFinite(dt)||dt<=0||Seconds+dt==Seconds)throw new InvalidOperationException("Gas timestep cannot advance representable time.");
            Array.Clear(changes);
            for(int y=0;y<Height;y++)for(int x=0;x<Width;x++)
            {
                int a=y*Width+x,b=y*Width+(x+1)%Width,c=((y+1)%Height)*Width+x;
                var fx=CompressibleGas.Rusanov(State[a],State[b],1,0,Gamma)*(dt/Dx);
                var fy=CompressibleGas.Rusanov(State[a],State[c],0,1,Gamma)*(dt/Dy);
                changes[a]=changes[a]-fx-fy;changes[b]+=fx;changes[c]+=fy;
            }
            // Validate the entire candidate before committing; never clamp density/energy.
            for(int i=0;i<State.Length;i++) { next[i]=State[i]+changes[i];_=CompressibleGas.Pressure(next[i],Gamma); }
            next.CopyTo(State,0);Seconds+=dt;remaining-=dt;steps++;
        }
        return steps;
    }
    public GasState Integral()
    {
        GasState total=default;foreach(var s in State)total+=s*(Dx*Dy);return total;
    }
}
