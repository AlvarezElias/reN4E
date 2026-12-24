using ReN4.Core.Model;
using ReN4.Web.Editing;

namespace ReN4.Web.Tests;

public class PageFollowerTests
{
    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private readonly Clock _clock = new();
    private readonly PageFollower _follower;

    private readonly EditorState _state = new(new Profile
    {
        Id = "p", Name = "P", Pages = [new Page { Id = "a" }, new Page { Id = "b" }, new Page { Id = "c" }],
    }, "r1");

    public PageFollowerTests() => _follower = new PageFollower(_clock);

    private string Page => _state.CurrentPage!.Id;

    [Fact]
    public void Sigue_al_equipo_cuando_no_se_esta_editando()
    {
        _follower.Observe(_state, "b", busy: false);
        Assert.Equal("b", Page);
        Assert.Null(_follower.Waiting);
    }

    [Fact]
    public void Mientras_se_edita_solo_avisa()
    {
        _follower.Observe(_state, "b", busy: true);
        Assert.Equal(("a", "b"), (Page, _follower.Waiting));

        // Finishing the edit does not move the page by surprise.
        _follower.Observe(_state, "b", busy: false);
        Assert.Equal(("a", "b"), (Page, _follower.Waiting));

        _follower.Observe(_state, "a", busy: true);
        Assert.Null(_follower.Waiting);
    }

    [Fact]
    public void Desactivado_o_con_otro_perfil_no_hace_nada()
    {
        _follower.Observe(_state, null, busy: false);
        _follower.Observe(_state, "desconocida", busy: false);
        _follower.Enabled = false;
        _follower.Observe(_state, "c", busy: false);
        Assert.Equal(("a", null), (Page, _follower.Waiting));
    }

    [Fact]
    public void Lo_que_pide_el_editor_le_gana_a_las_paginas_del_medio()
    {
        _follower.Observe(_state, "a", busy: false);
        _state.SelectPage(2);
        _follower.Asked("c");
        _follower.Observe(_state, "a", busy: false);
        _follower.Observe(_state, "b", busy: false);
        Assert.Equal("c", Page);
        _follower.Observe(_state, "c", busy: false);
        _follower.Observe(_state, "b", busy: false);
        Assert.Equal("b", Page);
    }

    [Fact]
    public void Si_el_equipo_no_llega_vuelve_a_seguirlo()
    {
        _follower.Observe(_state, "a", busy: false);
        _state.SelectPage(2);
        _follower.Asked("c");
        _clock.Now += PageFollower.Patience;
        _follower.Observe(_state, "b", busy: false);
        Assert.Equal("b", Page);
    }
}
