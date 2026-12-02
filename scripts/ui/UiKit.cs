using System;
using Godot;

namespace Calopset;

/// <summary>Cria controles nativos com a paleta do CALOPSET.</summary>
public static class UiKit
{
    // Centraliza as cores usadas nas telas.
    public static readonly Color Background = new("faf9f9");
    public static readonly Color Text = new("2f3342");
    public static readonly Color Muted = new("6c7283");
    public static readonly Color Primary = new("555b6e");
    public static readonly Color PrimaryDark = new("3d4254");
    public static readonly Color Teal = new("89b0ae");
    public static readonly Color Mint = new("bee3db");
    public static readonly Color Peach = new("ffd6ba");
    public static readonly Color Coral = new("e58f67");
    public static readonly Color Border = new("d9e6e3");

    // Define fundo, cantos e espaço interno dos painéis.
    public static StyleBoxFlat PanelStyle(Color? color = null, int radius = 18, int padding = 18)
    {
        return new StyleBoxFlat
        {
            BgColor = color ?? Colors.White,
            CornerRadiusTopLeft = radius,
            CornerRadiusTopRight = radius,
            CornerRadiusBottomLeft = radius,
            CornerRadiusBottomRight = radius,
            ContentMarginLeft = padding,
            ContentMarginRight = padding,
            ContentMarginTop = padding,
            ContentMarginBottom = padding,
        };
    }

    // Monta o tema padrão dos controles.
    public static Theme MakeTheme()
    {
        // Padroniza textos e espaçamentos.
        var result = new Theme { DefaultFontSize = 15 };
        result.SetColor("font_color", "Label", Text);
        result.SetColor("font_color", "RichTextLabel", Text);
        result.SetConstant("separation", "VBoxContainer", 12);
        result.SetConstant("separation", "HBoxContainer", 10);
        result.SetConstant("h_separation", "GridContainer", 12);
        result.SetConstant("v_separation", "GridContainer", 12);
        result.SetStylebox("panel", "PanelContainer", PanelStyle());
        // Diferencia os estados dos botões.
        result.SetStylebox("normal", "Button", PanelStyle(Primary, 14, 12));
        result.SetStylebox("hover", "Button", PanelStyle(PrimaryDark, 14, 12));
        result.SetStylebox("pressed", "Button", PanelStyle(PrimaryDark.Darkened(0.06f), 14, 12));
        result.SetStylebox("disabled", "Button", PanelStyle(new Color("e8eceb"), 14, 12));
        // Marca o controle selecionado pelo teclado.
        var focus = PanelStyle(Colors.Transparent, 14, 0);
        focus.SetBorderWidthAll(3);
        focus.BorderColor = Teal;
        result.SetStylebox("focus", "Button", focus);
        foreach (string property in new[] { "font_color", "font_hover_color", "font_pressed_color", "font_focus_color" })
            result.SetColor(property, "Button", Colors.White);
        result.SetColor("font_disabled_color", "Button", Muted);
        result.SetFontSize("font_size", "Button", 15);
        result.SetConstant("h_separation", "Button", 9);
        // Define bordas, seleção e cursor dos campos de texto.
        result.SetStylebox("normal", "LineEdit", InputStyle(Border));
        result.SetStylebox("focus", "LineEdit", InputStyle(Teal));
        result.SetStylebox("read_only", "LineEdit", PanelStyle(new Color("eef2f1"), 12, 13));
        result.SetColor("font_color", "LineEdit", Text);
        result.SetColor("font_placeholder_color", "LineEdit", Muted);
        result.SetColor("caret_color", "LineEdit", PrimaryDark);
        result.SetColor("selection_color", "LineEdit", Mint);
        result.SetColor("font_selected_color", "LineEdit", Text);
        // Define as cores das barras e a velocidade de rolagem.
        result.SetStylebox("background", "ProgressBar", PanelStyle(new Color("e4eeec"), 6, 0));
        result.SetStylebox("fill", "ProgressBar", PanelStyle(Teal, 6, 0));
        result.SetColor("font_color", "ProgressBar", Text);
        result.SetConstant("scroll_speed", "ScrollContainer", 40);
        return result;
    }

    // Cria a borda dos campos de texto.
    private static StyleBoxFlat InputStyle(Color border)
    {
        var style = PanelStyle(Colors.White, 12, 13);
        style.SetBorderWidthAll(2);
        style.BorderColor = border;
        return style;
    }

    // Cria um texto que pode quebrar linha.
    public static Label Label(string text, int fontSize = 16, Color? color = null)
    {
        var result = new Label
        {
            Text = text,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        result.AddThemeFontSizeOverride("font_size", fontSize);
        result.AddThemeColorOverride("font_color", color ?? Text);
        return result;
    }

    // Cria um botão e conecta a ação recebida.
    public static Button Button(string text, Action? action = null, bool secondary = false)
    {
        var result = new Button
        {
            Text = text,
            CustomMinimumSize = new Vector2(0, 48),
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            MouseDefaultCursorShape = Control.CursorShape.PointingHand,
            FocusMode = Control.FocusModeEnum.All,
        };
        // Aplica o estilo claro aos botões secundários.
        if (secondary)
        {
            result.AddThemeStyleboxOverride("normal", PanelStyle(new Color("e4eeec"), 14, 12));
            result.AddThemeStyleboxOverride("hover", PanelStyle(Mint, 14, 12));
            result.AddThemeStyleboxOverride("pressed", PanelStyle(Mint.Darkened(0.05f), 14, 12));
            foreach (string property in new[] { "font_color", "font_hover_color", "font_pressed_color", "font_focus_color" })
                result.AddThemeColorOverride(property, Text);
        }
        if (action is not null)
            result.Pressed += action;
        return result;
    }

    // Carrega o ícone sem distorcer a proporção.
    public static TextureRect Icon(string path, float side = 32)
    {
        var result = new TextureRect
        {
            CustomMinimumSize = new Vector2(side, side),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        if (!string.IsNullOrEmpty(path) && ResourceLoader.Exists(path))
            result.Texture = GD.Load<Texture2D>(path);
        return result;
    }

    // Agrupa o título e o subtítulo da tela.
    public static VBoxContainer Heading(string title, string subtitle = "")
    {
        var result = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        result.AddThemeConstantOverride("separation", 6);
        result.AddChild(Label(title, 26, PrimaryDark));
        if (!string.IsNullOrEmpty(subtitle))
            result.AddChild(Label(subtitle, 14, Muted));
        return result;
    }
}
