using System.Globalization;
using Planetary.Core;
using Planetary.Simulation;
using UnityEngine;
using Verse;

namespace Planetary.RimWorld;

// Independent dev laboratory; no mutations to the live planet or save.
public sealed class ClimateLabWindow : Window
{
    private ClimateWorker worker = new(new ClimateSettings());
    private ClimateSnapshot snapshot;
    private float solar = 1361, emissivity = .78f, temperature = 280, water = 100;
    private bool running, closed;
    private int tab;
    private float nextRefresh;
    private string status = "Отдельный эксперимент: мир и сохранение не меняются.";
    private static readonly string[] Tabs = ["Температура", "Вода / лёд", "Осадки", "Ветер", "Магнитное поле", "Балансы"];
    private int field;
    public override Vector2 InitialSize => new(1060, 740);
    public ClimateLabWindow()
    {
        snapshot = worker.Snapshot();
        doCloseX = true; doCloseButton = true; forcePause = true; absorbInputAroundWindow = true;
        optionalTitle = "Planetary — физический стенд (прототип)";
    }
    public override void DoWindowContents(Rect rect)
    {
        if (closed) return;
        if (Time.realtimeSinceStartup >= nextRefresh)
        {
            nextRefresh = Time.realtimeSinceStartup + .25f;
            snapshot = worker.Snapshot();
            if (worker.Failure != null) { running = false; status = "Ошибка: " + worker.Failure.Message; }
            if (running && worker.Pending == 0 && worker.Failure == null && !worker.TryAdvance(21600))
            { running = false; status = "Пакет не принят; время не отправлено."; }
        }
        float tabWidth = (rect.width - 10) / Tabs.Length;
        for (int i = 0; i < Tabs.Length; i++)
            if (Widgets.ButtonText(new Rect(i * tabWidth, 5, tabWidth - 4, 32), (tab == i ? "• " : "") + Tabs[i]))
            { tab = i; field = 0; }
        Widgets.Label(new Rect(0, 46, rect.width, 45), "Серая однослойная атмосфера + поверхность + вода. Горизонтальный перенос — диффузия, не ветер. Нет рельефа, океанских течений и циклонов.");
        float y = 100;
        Slider("Солнечный поток, Вт/м²", ref solar,0,2200,ref y);
        Slider("ИК epsilon атмосферы",ref emissivity,0,1,ref y);
        Slider("Начальная температура, K",ref temperature,230,310,ref y);
        Slider("Начальная вода, кг/м²",ref water,0,500,ref y);
        if (Widgets.ButtonText(new Rect(0,y,260,32),"Сброс с параметрами")) Reset();
        y += 38;
        if (Widgets.ButtonText(new Rect(0,y,125,32),"+ 6 часов"))
        {
            if (!worker.TryAdvance(21600)) status = "Не принято: очередь заполнена или решатель остановлен.";
        }
        if (Widgets.ButtonText(new Rect(135,y,125,32),running?"Пауза":"Пуск")) running = !running;
        y += 42;
        Widgets.Label(new Rect(0,y,260,85),"Ползунки применяются сбросом. Сброс меняет начальные условия, не изображает физический источник.");
        y += 90;
        Widgets.Label(new Rect(0,y,260,140),$"Сутки: {snapshot.Seconds/86400:F3}\nОчередь: {worker.Pending}\nПакет: {snapshot.LastStepMilliseconds:F2} мс\n{status}");
        var area = new Rect(285,100,rect.width-290,rect.height-190);
        if (tab == 3 || tab == 4)
        {
            Widgets.Label(area, tab == 3 ?
                "ВЕТЕР: нелинейный атмосферный решатель ещё не реализован. Диффузию нельзя показывать как ветер. Линейный волновой эталон остаётся отдельной диагностикой, а не климатом." :
                "МАГНИТНОЕ ПОЛЕ: модель ещё не реализована. Декоративное поле не подменяет магнитосферу, защиту от частиц и потери атмосферы.");
            return;
        }
        if (tab == 5)
        {
            Widgets.Label(area,Report());
            if (Widgets.ButtonText(new Rect(area.x,area.y+260,280,32),"Скопировать отчёт")) GUIUtility.systemCopyBuffer = Report();
            return;
        }
        string[] labels = tab == 0 ? ["Поверхность, K","Воздух, K"] : tab == 1 ? ["Пар, кг/м²","Лёд, кг/м²","Жидкость, кг/м²"] : ["Осадки, кг/м²","Испарение, кг/м²"];
        for (int i = 0; i < labels.Length; i++)
            if (Widgets.ButtonText(new Rect(area.x+i*190,area.y,185,30),(field==i?"• ":"")+labels[i])) field=i;
        double[] values = tab == 0 ? (field == 0 ? snapshot.SurfaceKelvin : snapshot.AirKelvin) :
            tab == 1 ? (field == 0 ? snapshot.Vapour : field == 1 ? snapshot.Ice : snapshot.Liquid) :
            field == 0 ? snapshot.Rain : snapshot.Evaporation;
        double low = values.Min(), high = values.Max();
        var map = new Rect(area.x,area.y+40,area.width,Math.Min(area.height-120,area.width/2));
        for (int row = 0; row < snapshot.Height; row++) for (int col = 0; col < snapshot.Width; col++)
        {
            double value = values[row*snapshot.Width+col];
            float t = high == low ? .5f : (float)((value-low)/(high-low));
            Widgets.DrawBoxSolid(new Rect(map.x+col*map.width/snapshot.Width,map.y+(snapshot.Height-1-row)*map.height/snapshot.Height,
                map.width/snapshot.Width+1,map.height/snapshot.Height+1),new Color(t,.2f+ .5f*(1-Math.Abs(2*t-1)),1-t));
        }
        Widgets.Label(new Rect(area.x,map.yMax+10,area.width,75),$"{labels[field]}: синий {low:F4} → красный {high:F4}. Шкала текущего поля.\nРавноплощадная longitude / sin(latitude) карта, не сетка мира RimWorld. Осадки/испарение — сумма за последний пакет.");
    }
    private void Slider(string label,ref float value,float min,float max,ref float y)
    {
        Widgets.Label(new Rect(0,y,260,25),$"{label}: {value:F2}"); y+=25;
        value=Widgets.HorizontalSlider(new Rect(0,y,260,22),value,min,max); y+=36;
    }
    private void Reset()
    {
        var settings=new ClimateSettings(SolarFlux:solar,AtmosphericEmissivity:emissivity,InitialTemperature:temperature,WaterKgPerSquareMeter:water);
        running=false; var old=worker; worker=new ClimateWorker(settings); snapshot=worker.Snapshot();
        _=Observe(old.DisposeAsync().AsTask()); status="Сброшен отдельный эксперимент; мир не изменён.";
    }
    private string Report() => "PLANETARY IN-GAME CLIMATE LAB — PROTOTYPE\n"+
        $"Game: {(global::RimWorld.VersionControl.CurrentVersionStringWithRev)}\n"+
        $"Physical seconds: {snapshot.Seconds.ToString("R",CultureInfo.InvariantCulture)}\n"+
        $"Water relative error: {snapshot.RelativeWaterError:E6}\nEnergy ledger residual: {snapshot.RelativeEnergyResidual:E6}\n"+
        $"Last batch: {snapshot.LastStepMilliseconds:F3} ms; queue: {worker.Pending}\n"+
        $"Surface K: {snapshot.SurfaceKelvin.Min():F4}..{snapshot.SurfaceKelvin.Max():F4}\n"+
        $"Air K: {snapshot.AirKelvin.Min():F4}..{snapshot.AirKelvin.Max():F4}\n"+
        $"Solar: {snapshot.Parameters.SolarFlux}; epsilon: {snapshot.Parameters.AtmosphericEmissivity}\n"+
        $"Failure: {worker.Failure?.Message ?? "none"}\n"+
        "NOT IMPLEMENTED: nonlinear wind, pressure dynamics, magnetosphere, terrain/ocean/sea level, live-world effects, lab Scribe.\n"+
        "Lab is independent of world; closing discards experiment. Timing is not game TPS.";
    public override void PostClose()
    {
        closed=true; running=false; _=Observe(worker.DisposeAsync().AsTask()); base.PostClose();
    }
    private static async Task Observe(Task task)
    {
        try { await task.ConfigureAwait(false); } catch { /* No game API on worker continuation. */ }
    }
}
