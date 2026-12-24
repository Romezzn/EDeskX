namespace EDeskX;

/// <summary>Reparto del espacio entre paneles. Lo usan por igual el escritorio real y la vista previa.</summary>
public static class Layout
{
    public static bool Reserves(PanelConfig p) => p.Enabled && p.Reserve && p.Edge != Edge.Flotante && p.AutoHide == HideMode.Nunca;
    public static Thickness Insets(Config c, PanelConfig p, Monitor m, List<Monitor> all)
    {
        var t = new Thickness(); if (p.Edge == Edge.Flotante) return t;
        var others = c.Panels.Where(o => o != p && Reserves(o) && Manager.Targets(o.Monitor, all).Contains(m)).ToList();
        double Sum(Edge e, bool onlyBefore) => others.Where(o => o.Edge == e && (!onlyBefore || c.Panels.IndexOf(o) < c.Panels.IndexOf(p))).Sum(o => o.Depth);
        double own = Reserves(p) ? Sum(p.Edge, true) : 0;
        if (p.IsVertical) { t.Top = Sum(Edge.Superior, false); t.Bottom = Sum(Edge.Inferior, false); }
        switch (p.Edge) { case Edge.Superior: t.Top = own; break; case Edge.Inferior: t.Bottom = own; break; case Edge.Izquierda: t.Left = own; break; case Edge.Derecha: t.Right = own; break; }
        return t;
    }
}
