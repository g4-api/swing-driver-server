package g4.swing.engine;

import java.awt.Component;
import java.awt.Container;
import java.awt.Dialog;
import java.awt.Point;
import java.awt.Rectangle;
import java.awt.Window;
import java.util.ArrayList;
import java.util.Arrays;
import java.util.List;
import javax.swing.JInternalFrame;
import javax.swing.JMenu;
import javax.swing.JMenuItem;
import javax.swing.JPopupMenu;

/**
 * The hierarchy of controls as the driver shows it. It differs from the one of AWT in one place: the items of a menu
 * always belong to their menu, whether the menu is open or not.
 */
final class ComponentTree {
    // Holds only static members, so nobody creates one.
    private ComponentTree() {
    }

    /** The controls inside a control. Hidden ones are included, so positions do not change when one is shown. */
    static List<Component> getChildren(Component component) {
        if (!(component instanceof Container)) {
            return new ArrayList<>();
        }

        List<Component> children = new ArrayList<>(Arrays.asList(((Container) component).getComponents()));

        // An open menu is drawn in another place of the window. Listing it there too shows every item twice.
        children.removeIf(i -> i instanceof JPopupMenu && ((JPopupMenu) i).getInvoker() instanceof JMenu);

        if (component instanceof JMenu) {
            children.addAll(Arrays.asList(((JMenu) component).getMenuComponents()));
        }

        return children;
    }

    // Returns the control that a person sees around this one. A submenu belongs to its menu.
    static Component getParent(Component component) {
        if (component instanceof Window) {
            return null;
        }

        Container parent = component.getParent();

        return parent instanceof JPopupMenu && ((JPopupMenu) parent).getInvoker() instanceof JMenu
            ? ((JPopupMenu) parent).getInvoker()
            : parent;
    }

    /** The window that shows the control, also for an item of a closed menu. */
    static Window getWindow(Component component) {
        Component current = component;

        while (current != null && !(current instanceof Window)) {
            current = getParent(current);
        }

        return (Window) current;
    }

    /** Tells whether the user can see the control, or open the menu that contains it. */
    static boolean isPresent(Component component) {
        Component current = component;

        while (!current.isShowing()) {
            Component parent = getParent(current);

            // Only a closed menu hides something that still counts as present.
            if (!current.isVisible() || !(parent instanceof JMenu)) {
                return false;
            }

            current = parent;
        }

        return true;
    }

    /** Tells whether the control is an item of a menu, and not a menu that lies directly on the menu bar. */
    static boolean isMenuItem(Component component) {
        return component instanceof JMenuItem && getParent(component) instanceof JMenu;
    }

    // Java also lists closed windows, so only the visible ones are returned.
    static List<Window> getWindows() {
        List<Window> windows = new ArrayList<>();

        for (Window window : Window.getWindows()) {
            if (window.isShowing()) {
                windows.add(window);
            }
        }

        return windows;
    }

    /**
     * The window at a place of the screen. AWT does not tell the order of its windows, so the preferred window and
     * the ones it owns come first, and later windows come before earlier ones.
     */
    static Window getWindowAt(Point point, Window preferred) {
        List<Window> windows = getWindows();
        Window found = null;

        for (int i = windows.size() - 1; i >= 0; i--) {
            Window window = windows.get(i);

            if (!new Rectangle(getScreenLocation(window), window.getSize()).contains(point)) {
                continue;
            }

            if (preferred == null || isOwnedBy(window, preferred)) {
                return window;
            }

            if (found == null) {
                found = window;
            }
        }

        return found;
    }

    /**
     * The place of a window on the screen. Linux moves a new window while it opens, and until Java hears of it the
     * bounds of the window still name the old place, so everything that compares places asks here.
     */
    static Point getScreenLocation(Window window) {
        return window.isShowing() ? window.getLocationOnScreen() : window.getLocation();
    }

    // Follows the owners up, because a dialog can open another dialog.
    static boolean isOwnedBy(Window window, Window owner) {
        for (Window current = window; current != null; current = current.getOwner()) {
            if (current == owner) {
                return true;
            }
        }

        return false;
    }

    /** Fails when the control takes no input, and says what is in the way. */
    static void assertInteractable(Component component) {
        if (!component.isEnabled()) {
            throw new EngineException(EngineException.NOT_INTERACTABLE, "The control is disabled.");
        }

        assertNotBlocked(getWindow(component));
    }

    /** Swing drops events for a blocked window without a word, so name the dialog that blocks it. */
    static void assertNotBlocked(Window window) {
        Dialog dialog = window == null ? null : getBlockingDialog(window);

        if (dialog != null) {
            throw new EngineException(EngineException.NOT_INTERACTABLE,
                "The dialog '" + dialog.getTitle() + "' blocks the window of the control.");
        }
    }

    /** The internal frame when the control is one, or the icon of one. */
    static JInternalFrame getInternalFrame(Component component) {
        if (component instanceof JInternalFrame.JDesktopIcon) {
            return ((JInternalFrame.JDesktopIcon) component).getInternalFrame();
        }

        return component instanceof JInternalFrame ? (JInternalFrame) component : null;
    }

    // Finds the modal dialog that keeps the window from taking input.
    private static Dialog getBlockingDialog(Window window) {
        // A modal dialog that is open was opened last or owns the ones after it, so it is not checked itself.
        if (window instanceof Dialog && ((Dialog) window).isModal()) {
            return null;
        }

        List<Window> owners = new ArrayList<>();

        for (Window owner = window; owner != null; owner = owner.getOwner()) {
            owners.add(owner);
        }

        // A document modal dialog blocks only its own family of windows, and the other kinds block all.
        for (Window other : getWindows()) {
            if (!(other instanceof Dialog) || owners.contains(other)) {
                continue;
            }

            Dialog dialog = (Dialog) other;
            boolean isBlocking = dialog.getModalityType() == Dialog.ModalityType.DOCUMENT_MODAL
                ? isOwnedBy(dialog, owners.get(owners.size() - 1))
                : dialog.isModal() && window.getModalExclusionType() == Dialog.ModalExclusionType.NO_EXCLUDE;

            if (isBlocking) {
                return dialog;
            }
        }

        return null;
    }
}
