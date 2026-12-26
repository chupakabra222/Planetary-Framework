namespace Planetary.Numerics;

// Independent exact 1-D ideal-gas Riemann reference (zero initial velocities).
// Used for tests, not a planetary event or a substitute for the numerical solver.
public static class ExactShockTube
{
    public static (double Density,double Velocity,double Pressure) Sample(double xOverTime,
        double leftDensity=1,double leftPressure=1,double rightDensity=.125,double rightPressure=.1,double gamma=1.4)
    {
        if (!double.IsFinite(xOverTime) || leftDensity<=0 || rightDensity<=0 || leftPressure<=0 || rightPressure<=0 || gamma<=1)
            throw new ArgumentException("Invalid Riemann reference state.");
        double cl=Math.Sqrt(gamma*leftPressure/leftDensity),cr=Math.Sqrt(gamma*rightPressure/rightDensity);
        double Function(double p,double rho,double p0,double c) => p>p0 ?
            (p-p0)*Math.Sqrt(2/((gamma+1)*rho)/(p+(gamma-1)/(gamma+1)*p0)) :
            2*c/(gamma-1)*(Math.Pow(p/p0,(gamma-1)/(2*gamma))-1);
        double low=0,high=Math.Max(leftPressure,rightPressure);
        while(Function(high,leftDensity,leftPressure,cl)+Function(high,rightDensity,rightPressure,cr)<0)high*=2;
        for(int i=0;i<100;i++)
        {
            double mid=(low+high)/2;
            if(Function(mid,leftDensity,leftPressure,cl)+Function(mid,rightDensity,rightPressure,cr)>0)high=mid;else low=mid;
        }
        double p=(low+high)/2,u=.5*(Function(p,rightDensity,rightPressure,cr)-Function(p,leftDensity,leftPressure,cl));
        bool left=xOverTime<=u;
        double density=left?leftDensity:rightDensity,pressure=left?leftPressure:rightPressure,c0=left?cl:cr;
        double direction=left?-1:1;
        if(p>pressure)
        {
            double shock=direction*c0*Math.Sqrt((gamma+1)/(2*gamma)*p/pressure+(gamma-1)/(2*gamma));
            if(direction*(xOverTime-shock)>=0)return(density,0,pressure);
            double ratio=p/pressure,beta=(gamma-1)/(gamma+1);
            return(density*(ratio+beta)/(beta*ratio+1),u,p);
        }
        double cstar=c0*Math.Pow(p/pressure,(gamma-1)/(2*gamma));
        double head=direction*c0,tail=u+direction*cstar;
        if(direction*(xOverTime-head)>=0)return(density,0,pressure);
        if(direction*(xOverTime-tail)<=0)return(density*Math.Pow(p/pressure,1/gamma),u,p);
        double velocity=2/(gamma+1)*(-direction*c0+xOverTime);
        double sound=2/(gamma+1)*(c0+direction*(gamma-1)*xOverTime/2);
        return(density*Math.Pow(sound/c0,2/(gamma-1)),velocity,pressure*Math.Pow(sound/c0,2*gamma/(gamma-1)));
    }
}
