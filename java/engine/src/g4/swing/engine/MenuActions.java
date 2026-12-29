package g4.swing.engine;

import java.awt.Component;
import java.util.ArrayList;
import java.util.Arrays;
import java.util.Collections;
import java.util.List;
import java.util.concurrent.atomic.AtomicReference;
import javax.swing.JMenu;
import javax.swing.JMenuBar;
import javax.swing.JMenuItem;
import javax.swing.JPopupMenu;
import javax.swing.MenuElement;
import javax.swing.MenuSelectionManager;
import javax.swing.event.ChangeListener;

/**
 * Chooses items of menus. Every menu on the way is opened, because many applications fill a menu when it opens.
 */
final class MenuActions {
    private final ComponentRegistry registry;

    MenuActions(ComponentRegistry registry) {
        this.registry = registry;
    }

    /**
     * Opens the context menu of a control and chooses an item. Swing closes a context menu when another window comes
     * to the front, so this remembers the menu and works with it even when it is closed again.
     */
    void chooseContext(String reference, List<String> names, InputActions input, long wait, long timeout)
        throws Exception {
        Component component = registry.resolve(reference);
        AtomicReference<JPopupMenu> opened = new AtomicReference<>();
        ChangeListener listener = e -> {
            JPopupMenu menu = getContextMenu();

            if (menu != null) {
                opened.compareAndSet(null, menu);
            }
        };

        EventThread.call(() -> {
            // An older menu can be taken for the new one.
            close();
            MenuSelectionManager.defaultManager().addChangeListener(listener);

            return null;
        }, timeout);

        try {
            input.clickRight(reference, timeout);
            JPopupMenu menu = Wait.until(opened::get, wait);

            if (menu == null) {
                throw new EngineException(EngineException.NOT_FOUND, "The control opened no context menu.");
            }

            choose(menu, names, wait, timeout);
        } finally {
            EventThread.post(() -> MenuSelectionManager.defaultManager().removeChangeListener(listener));
        }
    }

    /** Chooses the item that the texts lead to, below a menu bar, a menu, a context menu or a window. */
    void choose(String reference, List<String> names, long wait, long timeout) throws Exception {
        choose(registry.resolve(reference), names, wait, timeout);
    }

    // Opens one menu after the other and chooses the last item.
    private void choose(Component start, List<String> names, long wait, long timeout) throws Exception {
        if (names.isEmpty()) {
            throw new EngineException(EngineException.INVALID, "The path of the menu is empty.");
        }

        Component current = null;

        for (String name : names) {
            Component parent = current;
            JMenuItem next = Wait.until(
                () -> EventThread.call(
                    () -> find(parent == null ? getEntries(start, name) : open(parent), name), timeout),
                wait);

            if (next == null) {
                EventThread.call(MenuActions::close, timeout);
                throw new EngineException(EngineException.NOT_FOUND,
                    "The menu has no item '" + name + "' in the path " + names + ".");
            }

            current = next;
        }

        choose((JMenuItem) current, timeout);
    }

    /** Chooses one item, whether its menu is open or not. */
    void choose(JMenuItem item, long timeout) throws Exception {
        EventThread.call(() -> {
            // Block here, before a menu opens above a dialog that keeps it from closing.
            ComponentTree.assertInteractable(item);
            Component parent = ComponentTree.getParent(item);

            if (parent instanceof JMenu) {
                open(parent);
            }

            // The menu can enable or disable its items while it opens.
            if (!item.isEnabled()) {
                close();
                throw new EngineException(EngineException.NOT_INTERACTABLE, "The menu item is disabled.");
            }

            if (item instanceof JMenu) {
                open(item);
            } else {
                close();
            }

            return null;
        }, timeout);

        // Posted, so a failure in the listener belongs to the application and a dialog does not block the request.
        if (!(item instanceof JMenu)) {
            EventThread.post(() -> item.doClick(0));
        }

        EventThread.waitForEvents(timeout);
    }

    /** Opens a menu and the ones around it, and returns its entries. */
    private static List<Component> open(Component component) {
        if (!(component instanceof JMenu)) {
            return Collections.emptyList();
        }

        List<MenuElement> path = new ArrayList<>();
        Component current = component;

        while (current instanceof JMenu) {
            if (!current.isEnabled()) {
                close();
                throw new EngineException(EngineException.NOT_INTERACTABLE,
                    "The menu '" + ((JMenu) current).getText() + "' is disabled.");
            }

            path.add(0, ((JMenu) current).getPopupMenu());
            path.add(0, (JMenu) current);
            current = ComponentTree.getParent(current);
        }

        // A menu bar or a context menu starts the path.
        if (current instanceof MenuElement) {
            path.add(0, (MenuElement) current);
        }

        MenuSelectionManager.defaultManager().setSelectedPath(path.toArray(new MenuElement[0]));

        return Arrays.asList(((JMenu) component).getMenuComponents());
    }

    // Closes every open menu, so a failure leaves none behind.
    private static Object close() {
        MenuSelectionManager.defaultManager().clearSelectedPath();

        return null;
    }

    // Finds a visible item by its text.
    private static JMenuItem find(List<Component> entries, String name) {
        for (Component entry : entries) {
            if (entry instanceof JMenuItem && entry.isVisible() && name.equals(((JMenuItem) entry).getText())) {
                return (JMenuItem) entry;
            }
        }

        return null;
    }

    /** The entries of the first menu that has the name: the control itself, then an open context menu, then a bar. */
    private static List<Component> getEntries(Component start, String name) {
        if (start instanceof JMenu) {
            return open(start);
        }

        if (start instanceof JPopupMenu) {
            return ComponentTree.getChildren(start);
        }

        ComponentTree.assertNotBlocked(ComponentTree.getWindow(start));
        List<Component> menus = new ArrayList<>();
        JPopupMenu context = getContextMenu();

        if (context != null) {
            menus.add(context);
        }

        // Search inside the control itself, so the menu bar of an internal frame wins over the one of its window.
        addMenus(start, menus);

        for (Component menu : menus) {
            List<Component> entries = ComponentTree.getChildren(menu);

            if (find(entries, name) != null) {
                return entries;
            }
        }

        return Collections.emptyList();
    }

    // Finds the open menu that belongs to no menu bar.
    private static JPopupMenu getContextMenu() {
        for (MenuElement element : MenuSelectionManager.defaultManager().getSelectedPath()) {
            if (element instanceof JPopupMenu && !(((JPopupMenu) element).getInvoker() instanceof JMenu)) {
                return (JPopupMenu) element;
            }
        }

        return null;
    }

    // Collects the menu bars and the open menus below a control.
    private static void addMenus(Component component, List<Component> menus) {
        if (!component.isShowing()) {
            return;
        }

        if (component instanceof JMenuBar || component instanceof JPopupMenu) {
            menus.add(component);

            return;
        }

        for (Component child : ComponentTree.getChildren(component)) {
            addMenus(child, menus);
        }
    }
}
