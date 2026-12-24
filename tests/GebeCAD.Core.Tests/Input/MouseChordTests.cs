using GebeCAD.Core.Geometry;
using GebeCAD.Core.Input;

namespace GebeCAD.Core.Tests.Input;

public class MouseChordTests
{
    private static readonly Vec2 A = new(10, 10);
    private static readonly Vec2 B = new(12, 11);

    private static MouseAction[] Actions(IReadOnlyList<MouseEvent> events) => events.Select(e => e.Action).ToArray();

    [Fact]
    public void LeftClick_ActsOnRelease_AtThePressPosition()
    {
        var m = new MouseChord();
        Assert.Empty(m.LeftDown(A, 1));
        var up = m.LeftUp(B);
        Assert.Equal([MouseAction.Click], Actions(up));
        Assert.Equal(A, up[0].Position);
        Assert.True(m.IsIdle);
    }

    [Fact]
    public void LeftPress_ForDragTools_ActsAtOnce()
    {
        var m = new MouseChord { ActsOnPress = true };
        Assert.Equal([MouseAction.Press], Actions(m.LeftDown(A, 1)));
        Assert.Empty(m.LeftUp(B));
        Assert.True(m.IsIdle);
    }

    [Fact]
    public void DoubleClick_Finishes_AndSwallowsRelease()
    {
        var m = new MouseChord();
        m.LeftDown(A, 1);
        m.LeftUp(A);
        Assert.Equal([MouseAction.DoubleClick], Actions(m.LeftDown(A, 2)));
        Assert.Empty(m.LeftUp(A));
        Assert.True(m.IsIdle);
    }

    [Fact]
    public void RightClick_Finishes_OnRelease()
    {
        var m = new MouseChord();
        Assert.Empty(m.RightDown(A));
        Assert.Equal([MouseAction.Finish], Actions(m.RightUp(A)));
    }

    [Fact]
    public void Chord_LeftThenRight()
    {
        var m = new MouseChord();
        Assert.Empty(m.LeftDown(A, 1));
        Assert.Empty(m.RightDown(B));
        Assert.Empty(m.LeftUp(B));
        var up = m.RightUp(B);
        Assert.Equal([MouseAction.Chord], Actions(up));
        Assert.Equal(A, up[0].Position);
        Assert.True(m.IsIdle);
    }

    [Fact]
    public void Chord_RightThenLeft_ReleaseLeftFirst()
    {
        var m = new MouseChord();
        var all = new List<MouseEvent>();
        all.AddRange(m.RightDown(A));
        all.AddRange(m.LeftDown(B, 1));
        all.AddRange(m.LeftUp(B));
        all.AddRange(m.RightUp(B));
        Assert.Equal([MouseAction.Chord], Actions(all));
        Assert.Equal(A, all[0].Position);
    }

    [Fact]
    public void Chord_AfterPress_CancelsThePress()
    {
        var m = new MouseChord { ActsOnPress = true };
        var all = new List<MouseEvent>();
        all.AddRange(m.LeftDown(A, 1));
        all.AddRange(m.RightDown(A));
        all.AddRange(m.RightUp(A));
        all.AddRange(m.LeftUp(A));
        Assert.Equal([MouseAction.Press, MouseAction.CancelPress, MouseAction.Chord], Actions(all));
    }

    [Fact]
    public void Reset_MidChord_EmitsNothing()
    {
        var m = new MouseChord();
        m.LeftDown(A, 1);
        m.RightDown(A);
        m.Reset();
        Assert.True(m.IsIdle);
        Assert.Empty(m.LeftUp(A));
        Assert.Empty(m.RightUp(A));
    }

    [Fact]
    public void UpWithoutDown_EmitsNothing()
    {
        var m = new MouseChord();
        Assert.Empty(m.LeftUp(A));
        Assert.Empty(m.RightUp(A));
    }

    [Fact]
    public void AfterAChord_TheNextClickIsNormal()
    {
        var m = new MouseChord();
        m.LeftDown(A, 1);
        m.RightDown(A);
        m.LeftUp(A);
        m.RightUp(A);
        m.LeftDown(B, 1);
        Assert.Equal([MouseAction.Click], Actions(m.LeftUp(B)));
    }

    [Fact]
    public void Arrastrar_es_dos_clics_si_la_herramienta_lo_pide()
    {
        var m = new MouseChord { DragAsTwoClicks = true };
        Assert.Empty(m.LeftDown(A, 1));
        var up = m.LeftUp(new Vec2(80, 40));
        Assert.Equal([MouseAction.Click, MouseAction.Click], Actions(up));
        Assert.Equal(A, up[0].Position);
        Assert.Equal(new Vec2(80, 40), up[1].Position);
    }

    [Fact]
    public void Un_temblor_al_hacer_clic_no_es_arrastrar()
    {
        var m = new MouseChord { DragAsTwoClicks = true };
        m.LeftDown(A, 1);
        Assert.Equal([MouseAction.Click], Actions(m.LeftUp(B)));
    }

    [Fact]
    public void Sin_pedirlo_arrastrar_sigue_siendo_un_clic()
    {
        var m = new MouseChord();
        m.LeftDown(A, 1);
        Assert.Equal([MouseAction.Click], Actions(m.LeftUp(new Vec2(80, 40))));
    }

    [Fact]
    public void Al_arrastrar_el_primer_clic_llega_en_cuanto_se_mueve()
    {
        var m = new MouseChord { DragAsTwoClicks = true };
        m.LeftDown(A, 1);
        Assert.Empty(m.Move(B));
        var start = m.Move(new Vec2(40, 40));
        Assert.Equal([MouseAction.Click], Actions(start));
        Assert.Equal(A, start[0].Position);
        Assert.Empty(m.Move(new Vec2(60, 50)));
        var end = m.LeftUp(new Vec2(80, 40));
        Assert.Equal([MouseAction.Click], Actions(end));
        Assert.Equal(new Vec2(80, 40), end[0].Position);
        Assert.True(m.IsIdle);
    }

    [Fact]
    public void Sin_arrastre_de_dos_pasos_mover_no_manda_nada()
    {
        var m = new MouseChord();
        m.LeftDown(A, 1);
        Assert.Empty(m.Move(new Vec2(80, 40)));
        Assert.Empty(new MouseChord { DragAsTwoClicks = true }.Move(new Vec2(80, 40)));
    }

    [Fact]
    public void El_arrastre_de_dos_pasos_se_decide_al_pulsar_y_no_cambia_a_mitad()
    {
        // Segundo clic de una línea: la herramienta ya no admite arrastre. Si al pulsar se mueve un poco la mano,
        // sigue siendo un solo clic (antes cerraba la línea y empezaba otra al soltar).
        var m = new MouseChord { DragAsTwoClicks = false };
        m.LeftDown(A, 1);
        m.DragAsTwoClicks = true;
        Assert.Empty(m.Move(new Vec2(40, 40)));
        var up = m.LeftUp(new Vec2(40, 40));
        Assert.Equal([MouseAction.Click], Actions(up));
        Assert.Equal(A, up[0].Position);
    }

    [Fact]
    public void Arrastre_empezado_termina_aunque_la_herramienta_cambie_de_paso()
    {
        var m = new MouseChord { DragAsTwoClicks = true };
        m.LeftDown(A, 1);
        Assert.Equal([MouseAction.Click], Actions(m.Move(new Vec2(40, 40))));
        m.DragAsTwoClicks = false;
        Assert.Equal([MouseAction.Click], Actions(m.LeftUp(new Vec2(80, 40))));
    }

    // ---------- Con la mano rápida (0.52.2) ----------

    /// <summary>Clic y salir corriendo: al soltar, el ratón ya va lejos. No es arrastrar (dejaba líneas minúsculas).</summary>
    [Fact]
    public void Clic_y_salir_corriendo_es_un_clic_donde_se_pulso()
    {
        var m = new MouseChord { DragAsTwoClicks = true };
        m.LeftDown(A, 1);
        var up = m.LeftUp(new Vec2(80, 40), heldMs: 120);
        Assert.Equal([MouseAction.Click], Actions(up));
        Assert.Equal(A, up[0].Position);
        Assert.True(m.IsIdle);
    }

    [Fact]
    public void Clic_y_salir_corriendo_con_el_movimiento_ya_visto_no_pone_el_segundo()
    {
        var m = new MouseChord { DragAsTwoClicks = true };
        m.LeftDown(A, 1);
        Assert.Equal([MouseAction.Click], Actions(m.Move(new Vec2(40, 40))));
        Assert.Empty(m.LeftUp(new Vec2(80, 40), heldMs: 120));
        Assert.True(m.IsIdle);
        // Y el siguiente clic es normal.
        m.DragAsTwoClicks = false;
        m.LeftDown(B, 1);
        Assert.Equal([MouseAction.Click], Actions(m.LeftUp(B, heldMs: 90)));
    }

    [Fact]
    public void Con_el_boton_pulsado_un_rato_si_es_arrastrar()
    {
        var m = new MouseChord { DragAsTwoClicks = true };
        m.LeftDown(A, 1);
        m.Move(new Vec2(40, 40));
        Assert.Equal([MouseAction.Click], Actions(m.LeftUp(new Vec2(80, 40), heldMs: 400)));
    }
}
