package g4.swing.simulator;

import java.awt.Color;
import java.awt.Font;
import java.awt.FontFormatException;
import java.awt.Insets;
import java.io.IOException;
import java.io.InputStream;
import java.util.Collections;
import javax.swing.BorderFactory;
import javax.swing.UIDefaults;
import javax.swing.UIManager;
import javax.swing.UnsupportedLookAndFeelException;
import javax.swing.plaf.BorderUIResource;
import javax.swing.plaf.ColorUIResource;
import javax.swing.plaf.FontUIResource;
import javax.swing.plaf.metal.DefaultMetalTheme;
import javax.swing.plaf.metal.MetalLookAndFeel;

/**
 * The colours and fonts of the G4 inspectors: near-black surfaces, soft white text and one electric blue accent.
 */
final class G4Theme extends DefaultMetalTheme {
    static final ColorUIResource BACKGROUND = new ColorUIResource(0x0F0F11);
    static final ColorUIResource PANEL = new ColorUIResource(0x151518);
    static final ColorUIResource CONTROL = new ColorUIResource(0x1C1C20);
    static final ColorUIResource HOVER = new ColorUIResource(0x232328);
    static final ColorUIResource DIVIDER = new ColorUIResource(0x26262B);
    static final ColorUIResource BORDER = new ColorUIResource(0x34343A);
    static final ColorUIResource TEXT = new ColorUIResource(0xE4E4E7);
    static final ColorUIResource TEXT_SECONDARY = new ColorUIResource(0xA1A1AA);
    static final ColorUIResource TEXT_DISABLED = new ColorUIResource(0x71717A);
    static final ColorUIResource TEXT_INVERSE = new ColorUIResource(0x0A0A0B);
    static final ColorUIResource ACCENT = new ColorUIResource(0x00D4FF);

    /** The subtle accent of the inspector on top of its panel colour, because Swing paints no transparency here. */
    static final ColorUIResource SELECTION = new ColorUIResource(0x123039);

    private static final FontUIResource REGULAR = readFont("IBMPlexSans-Regular.ttf", Font.PLAIN);
    private static final FontUIResource STRONG = readFont("IBMPlexSans-SemiBold.ttf", Font.BOLD);

    // Only apply creates the theme.
    private G4Theme() {
    }

    // Sets the colors and fonts before the first control exists, because later ones do not reach it.
    static void apply() throws UnsupportedLookAndFeelException {
        MetalLookAndFeel.setCurrentTheme(new G4Theme());
        UIManager.setLookAndFeel(new MetalLookAndFeel());
        UIDefaults defaults = UIManager.getDefaults();
        defaults.put("swing.boldMetal", Boolean.FALSE);

        // Metal paints a gradient on these controls. The G4 surfaces are flat.
        for (String name : new String[] {"Button", "CheckBox", "RadioButton", "ToggleButton", "ScrollBar", "Slider",
            "MenuBar", "InternalFrame.activeTitle", "InternalFrame.inactiveTitle"}) {
            defaults.put(name + (name.contains(".") ? "Gradient" : ".gradient"),
                Collections.unmodifiableList(java.util.Arrays.asList(0.5f, 0.0f, CONTROL, CONTROL, CONTROL)));
        }

        for (String name : new String[] {"Table", "List", "Tree", "TextField", "TextArea", "ComboBox",
            "PasswordField", "FormattedTextField"}) {
            defaults.put(name + ".selectionBackground", SELECTION);
            defaults.put(name + ".selectionForeground", ACCENT);
        }

        for (String name : new String[] {"Table", "List", "Tree"}) {
            defaults.put(name + ".background", PANEL);
        }

        defaults.put("Tree.textBackground", PANEL);
        defaults.put("Tree.selectionBorderColor", ACCENT);
        defaults.put("Table.gridColor", DIVIDER);
        defaults.put("Table.focusCellHighlightBorder", line(ACCENT, 0));
        defaults.put("List.focusCellHighlightBorder", BorderFactory.createEmptyBorder(1, 1, 1, 1));
        defaults.put("TableHeader.background", CONTROL);
        defaults.put("TableHeader.foreground", TEXT_SECONDARY);
        defaults.put("TableHeader.cellBorder", line(DIVIDER, 5));
        defaults.put("TextField.border", line(BORDER, 6));
        defaults.put("PasswordField.border", line(BORDER, 6));
        defaults.put("FormattedTextField.border", line(BORDER, 6));
        defaults.put("Button.border", line(BORDER, 7));
        defaults.put("ToggleButton.border", line(BORDER, 7));
        defaults.put("ScrollPane.border", line(DIVIDER, 0));
        defaults.put("PopupMenu.border", line(BORDER, 4));
        defaults.put("MenuBar.border", BorderFactory.createMatteBorder(0, 0, 1, 0, DIVIDER));
        defaults.put("SplitPane.border", BorderFactory.createEmptyBorder());
        defaults.put("SplitPaneDivider.border", BorderFactory.createEmptyBorder());
        defaults.put("SplitPane.dividerSize", 6);
        defaults.put("InternalFrame.border", line(BORDER, 0));
        defaults.put("InternalFrame.icon", null);
        defaults.put("Button.select", HOVER);
        defaults.put("ToggleButton.select", SELECTION);
        defaults.put("Button.focus", ACCENT);
        defaults.put("Menu.border", BorderFactory.createEmptyBorder(5, 8, 5, 8));
        defaults.put("MenuItem.border", BorderFactory.createEmptyBorder(5, 8, 5, 8));
        defaults.put("TabbedPane.selected", CONTROL);
        defaults.put("TabbedPane.contentAreaColor", PANEL);
        defaults.put("TabbedPane.background", BACKGROUND);
        defaults.put("TabbedPane.unselectedBackground", BACKGROUND);
        defaults.put("TabbedPane.foreground", TEXT);
        defaults.put("TabbedPane.selectHighlight", ACCENT);
        defaults.put("TabbedPane.tabInsets", new Insets(6, 14, 6, 14));
        defaults.put("ProgressBar.foreground", ACCENT);
        defaults.put("ProgressBar.selectionBackground", TEXT);
        defaults.put("ProgressBar.selectionForeground", TEXT_INVERSE);
        defaults.put("ProgressBar.border", line(BORDER, 0));
        defaults.put("Slider.altTrackColor", ACCENT);
        defaults.put("ToolTip.background", CONTROL);
        defaults.put("ToolTip.foreground", TEXT);
        defaults.put("ToolTip.border", line(BORDER, 5));
        defaults.put("Desktop.background", BACKGROUND);
        defaults.put("ComboBox.background", CONTROL);

        // Metal paints a pattern of dots with these two colours. The same colour everywhere hides it.
        for (String name : new String[] {"thumb", "thumbShadow", "thumbHighlight", "shadow", "darkShadow"}) {
            defaults.put("ScrollBar." + name, BORDER);
        }
        defaults.put("ScrollBar.background", PANEL);
        defaults.put("Tree.rowHeight", 26);
        defaults.put("TextField.caretForeground", ACCENT);
        defaults.put("PasswordField.caretForeground", ACCENT);
        defaults.put("TextArea.caretForeground", ACCENT);
    }

    // Returns the font of the headings in another size.
    static Font getStrongFont(float size) {
        return STRONG.deriveFont(size);
    }

    // Creates a thin line with space inside it.
    private static BorderUIResource line(Color color, int padding) {
        int side = padding == 0 ? 0 : padding + 4;

        return new BorderUIResource(BorderFactory.createCompoundBorder(
            BorderFactory.createLineBorder(color),
            BorderFactory.createEmptyBorder(padding, side, padding, side)));
    }

    // Reads a font of the program, and falls back to one of Java when that fails.
    private static FontUIResource readFont(String name, int fallbackStyle) {
        try (InputStream stream = G4Theme.class.getResourceAsStream("fonts/" + name)) {
            return new FontUIResource(Font.createFont(Font.TRUETYPE_FONT, stream).deriveFont(14f));
        } catch (IOException | FontFormatException e) {
            // The simulator works without its font, so a broken one is only a matter of looks.
            return new FontUIResource(Font.SANS_SERIF, fallbackStyle, 14);
        }
    }

    @Override
    public String getName() {
        return "G4";
    }

    @Override
    protected ColorUIResource getPrimary1() {
        return ACCENT;
    }

    @Override
    protected ColorUIResource getPrimary2() {
        return SELECTION;
    }

    @Override
    protected ColorUIResource getPrimary3() {
        return SELECTION;
    }

    @Override
    protected ColorUIResource getSecondary1() {
        return BORDER;
    }

    @Override
    protected ColorUIResource getSecondary2() {
        return BORDER;
    }

    @Override
    protected ColorUIResource getSecondary3() {
        return PANEL;
    }

    @Override
    protected ColorUIResource getWhite() {
        return CONTROL;
    }

    @Override
    protected ColorUIResource getBlack() {
        return TEXT;
    }

    @Override
    public ColorUIResource getInactiveControlTextColor() {
        return TEXT_DISABLED;
    }

    @Override
    public ColorUIResource getInactiveSystemTextColor() {
        return TEXT_DISABLED;
    }

    @Override
    public ColorUIResource getMenuDisabledForeground() {
        return TEXT_DISABLED;
    }

    @Override
    public ColorUIResource getMenuSelectedForeground() {
        return ACCENT;
    }

    @Override
    public FontUIResource getControlTextFont() {
        return REGULAR;
    }

    @Override
    public FontUIResource getSystemTextFont() {
        return REGULAR;
    }

    @Override
    public FontUIResource getUserTextFont() {
        return REGULAR;
    }

    @Override
    public FontUIResource getMenuTextFont() {
        return REGULAR;
    }

    @Override
    public FontUIResource getWindowTitleFont() {
        return STRONG;
    }

    @Override
    public FontUIResource getSubTextFont() {
        return REGULAR;
    }
}
