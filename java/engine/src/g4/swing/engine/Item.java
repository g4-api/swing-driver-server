package g4.swing.engine;

import java.awt.Component;
import java.awt.Point;
import java.awt.Rectangle;
import java.util.Collections;
import java.util.List;
import java.util.Map;

/**
 * Something a control paints that is no control itself, such as a cell of a table or a node of a tree.
 *
 * <p>An item is created for one request. Its key finds it again in the next one, so nothing has to be kept.</p>
 */
abstract class Item {
    /** The control that paints the item. */
    final Component owner;

    Item(Component owner) {
        this.owner = owner;
    }

    /** Identifies the item inside its control. */
    abstract String getKey();

    /** The name of the element, such as {@code Cell}. */
    abstract String getType();

    /** The path below the control, such as {@code /Row[3]/Cell[1]}. */
    abstract String getPath();

    /** The position among the items around it, counted from 0. */
    abstract int getIndex();

    /** The text the user sees, or null when it must not leave the application. */
    abstract String getText();

    /** The place inside the control, or null when the item is not painted now. */
    abstract Rectangle getBounds();

    abstract boolean isSelected();

    boolean isEnabled() {
        return owner.isEnabled();
    }

    /** Adds the members that only this kind of item has. */
    void describe(Map<String, Object> node) {
    }

    List<? extends Item> getChildren() {
        return Collections.emptyList();
    }

    /** Scrolls the item into view and returns its place, or null when the item has none. */
    Rectangle reveal() {
        return null;
    }

    /** Selects the item without the mouse. Used for the items that {@link #isPainted} excludes. */
    void select() {
        throw new EngineException(EngineException.NOT_INTERACTABLE, "The item cannot be selected.");
    }

    /** Tells whether a click with the mouse is the way to select the item. */
    boolean isPainted() {
        return true;
    }

    /** The middle of the visible part, after the item was scrolled into view. */
    Point getClickPoint() {
        Rectangle bounds = reveal();
        Rectangle visible = bounds == null ? new Rectangle() : bounds.intersection(getVisibleArea());

        if (visible.isEmpty()) {
            throw new EngineException(EngineException.NOT_INTERACTABLE, "No part of the item is visible.");
        }

        return new Point(visible.x + visible.width / 2, visible.y + visible.height / 2);
    }

    // The part of the control that its scroll pane shows.
    private Rectangle getVisibleArea() {
        return ((javax.swing.JComponent) owner).getVisibleRect();
    }
}
