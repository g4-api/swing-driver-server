package g4.swing.engine;

import java.awt.Component;
import java.awt.Point;
import java.awt.Rectangle;
import java.util.ArrayList;
import java.util.List;
import java.util.Map;
import javax.swing.JComboBox;
import javax.swing.JList;
import javax.swing.JTabbedPane;
import javax.swing.ListCellRenderer;

/**
 * One entry of a list or a combo box, or one tab.
 */
final class ListItem extends Item {
    private final int index;

    ListItem(Component owner, int index) {
        super(owner);
        this.index = index;
    }

    // Counts the entries of a list, a combo box or a row of tabs.
    static int getCount(Component owner) {
        if (owner instanceof JList) {
            return ((JList<?>) owner).getModel().getSize();
        }

        if (owner instanceof JComboBox) {
            return ((JComboBox<?>) owner).getItemCount();
        }

        return owner instanceof JTabbedPane ? ((JTabbedPane) owner).getTabCount() : 0;
    }

    // Returns the entries, and only a part of them when there are very many.
    static List<ListItem> getItems(Component owner) {
        int first = 0;
        int last = getCount(owner) - 1;

        // A long list shows a part of its entries. A combo box is closed, so its first entries stand for the rest.
        if (last >= Items.MAXIMUM_ITEMS) {
            last = Items.MAXIMUM_ITEMS - 1;

            if (owner instanceof JList) {
                first = Math.max(((JList<?>) owner).getFirstVisibleIndex(), 0);
                last = ((JList<?>) owner).getLastVisibleIndex();
            }
        }

        List<ListItem> items = new ArrayList<>();

        for (int i = first; i <= last; i++) {
            items.add(new ListItem(owner, i));
        }

        return items;
    }

    // Returns the entry under a point, or null between and behind the entries.
    static ListItem getItemAt(Component owner, Point point) {
        int index = -1;

        if (owner instanceof JTabbedPane) {
            index = ((JTabbedPane) owner).indexAtLocation(point.x, point.y);
        } else if (owner instanceof JList) {
            // The list returns its closest entry, also for the empty space below the last one.
            index = ((JList<?>) owner).locationToIndex(point);
            Rectangle bounds = index < 0 ? null : ((JList<?>) owner).getCellBounds(index, index);
            index = bounds != null && bounds.contains(point) ? index : -1;
        }

        return index < 0 ? null : new ListItem(owner, index);
    }

    @Override
    String getKey() {
        return "item." + index;
    }

    @Override
    int getIndex() {
        return index;
    }

    @Override
    String getType() {
        return owner instanceof JTabbedPane ? "Tab" : "Item";
    }

    @Override
    String getPath() {
        return "/" + getType() + "[" + index + "]";
    }

    @Override
    String getText() {
        if (owner instanceof JTabbedPane) {
            return ((JTabbedPane) owner).getTitleAt(index);
        }

        if (owner instanceof JComboBox) {
            // The renderer needs a list. An empty one is enough, and it leaves the model of the application alone.
            JComboBox<?> combo = (JComboBox<?>) owner;

            return getText(combo.getRenderer(), new JList<>(), combo.getItemAt(index));
        }

        JList<?> list = (JList<?>) owner;

        return getText(list.getCellRenderer(), list, list.getModel().getElementAt(index));
    }

    @Override
    Rectangle getBounds() {
        if (owner instanceof JTabbedPane) {
            return ((JTabbedPane) owner).getBoundsAt(index);
        }

        return owner instanceof JList ? ((JList<?>) owner).getCellBounds(index, index) : null;
    }

    @Override
    boolean isSelected() {
        if (owner instanceof JTabbedPane) {
            return ((JTabbedPane) owner).getSelectedIndex() == index;
        }

        return owner instanceof JList
            ? ((JList<?>) owner).isSelectedIndex(index)
            : ((JComboBox<?>) owner).getSelectedIndex() == index;
    }

    @Override
    boolean isEnabled() {
        return owner.isEnabled() && (!(owner instanceof JTabbedPane) || ((JTabbedPane) owner).isEnabledAt(index));
    }

    @Override
    void describe(Map<String, Object> node) {
        node.put("index", index);
    }

    @Override
    Rectangle reveal() {
        if (owner instanceof JList) {
            ((JList<?>) owner).ensureIndexIsVisible(index);
        }

        return getBounds();
    }

    @Override
    void select() {
        if (owner instanceof JTabbedPane) {
            ((JTabbedPane) owner).setSelectedIndex(index);
        } else {
            ((JComboBox<?>) owner).setSelectedIndex(index);
        }
    }

    /** The entries of a closed combo box and the tabs that are scrolled away have no place to click. */
    @Override
    boolean isPainted() {
        return owner instanceof JList;
    }

    // Asks the renderer, because it decides what a person sees.
    @SuppressWarnings({"unchecked", "rawtypes"})
    private String getText(ListCellRenderer renderer, JList<?> list, Object value) {
        Component component = renderer.getListCellRendererComponent(list, value, index, isSelected(), false);

        return Items.getText(component, value);
    }
}
