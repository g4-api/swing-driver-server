package g4.swing.engine;

import java.awt.Component;
import java.awt.Point;
import java.awt.Rectangle;
import java.util.ArrayList;
import java.util.Arrays;
import java.util.HashSet;
import java.util.List;
import java.util.Map;
import java.util.Set;
import javax.swing.JTree;
import javax.swing.tree.TreePath;

/**
 * One node of a tree. Its key and its path are the positions of the node and its parents.
 */
final class TreeItem extends Item {
    private final JTree tree;
    private final TreePath path;
    private final List<Integer> positions;

    /** The nodes to list as children, or null for all. */
    private final Set<TreePath> listed;

    // Keeps the way to the node by positions, because two nodes can have the same text.
    private TreeItem(JTree tree, TreePath path, List<Integer> positions, Set<TreePath> listed) {
        super(tree);
        this.tree = tree;
        this.path = path;
        this.positions = positions;
        this.listed = listed;
    }

    // Tells whether the tree is too large to list all of it.
    static boolean isPartial(JTree tree) {
        return tree.getRowCount() > Items.MAXIMUM_ITEMS;
    }

    /** The nodes at the top: the root, or its children when the tree hides the root. */
    static List<TreeItem> getRoots(JTree tree) {
        TreeItem root = newRoot(tree, isPartial(tree) ? getVisiblePaths(tree) : null);
        List<TreeItem> roots = new ArrayList<>();

        if (root != null && tree.isRootVisible()) {
            roots.add(root);
        } else if (root != null) {
            roots.addAll(root.getChildren());
        }

        return roots;
    }

    /** The node that lists every child, whatever the size of the tree. */
    static TreeItem newRoot(JTree tree) {
        return newRoot(tree, null);
    }

    // Follows the positions down from the root, or returns null when the way is gone.
    static TreeItem resolve(JTree tree, List<Integer> positions) {
        TreeItem item = newRoot(tree);

        for (int position : positions) {
            item = item == null || position < 0 || position >= item.getChildCount() ? null : item.getChild(position);
        }

        return item;
    }

    // Returns the node under a point, or null beside the nodes.
    static TreeItem getNodeAt(JTree tree, Point point) {
        TreePath path = tree.getPathForLocation(point.x, point.y);

        return path == null ? null : get(tree, path);
    }

    /** The node at the end of a path. */
    static TreeItem get(JTree tree, TreePath path) {
        List<Integer> positions = new ArrayList<>();

        for (int i = 1; i < path.getPathCount(); i++) {
            positions.add(tree.getModel().getIndexOfChild(path.getPathComponent(i - 1), path.getPathComponent(i)));
        }

        return resolve(tree, positions);
    }

    @Override
    String getKey() {
        StringBuilder key = new StringBuilder("node");
        positions.forEach(i -> key.append('.').append(i));

        return key.toString();
    }

    @Override
    int getIndex() {
        return positions.isEmpty() ? 0 : positions.get(positions.size() - 1);
    }

    /** The way from the tree to this node by the texts, and by the position where a text repeats. */
    String getLocator() {
        TreeItem node = newRoot(tree);
        StringBuilder locator = new StringBuilder(tree.isRootVisible() ? getStep(node, Arrays.asList(node)) : "");

        for (int position : positions) {
            List<TreeItem> siblings = new ArrayList<>();

            // Comparing the texts of very many nodes makes the user wait, so use the position there.
            if (node.getChildCount() > Items.MAXIMUM_ITEMS) {
                node = node.getChild(position);
                locator.append("/Node[@index='").append(position).append("']");
                continue;
            }

            for (int i = 0; i < node.getChildCount(); i++) {
                siblings.add(node.getChild(i));
            }

            node = siblings.get(position);
            locator.append(getStep(node, siblings));
        }

        return locator.toString();
    }

    // Writes one level of the way.
    private static String getStep(TreeItem node, List<TreeItem> siblings) {
        String text = node.getText();
        boolean isUnique = Locators.isUsable(text)
            && siblings.stream().filter(i -> text.equals(i.getText())).count() == 1;

        return "/Node[" + (isUnique ? "@text=" + Locators.quote(text) : "@index='" + node.getIndex() + "'") + "]";
    }

    @Override
    String getType() {
        return "Node";
    }

    @Override
    String getPath() {
        StringBuilder text = new StringBuilder(tree.isRootVisible() ? "/Node[0]" : "");
        positions.forEach(i -> text.append("/Node[").append(i).append(']'));

        return text.toString();
    }

    @Override
    String getText() {
        Object value = path.getLastPathComponent();
        int row = tree.getRowForPath(path);

        if (tree.getCellRenderer() == null) {
            return tree.convertValueToText(value, isSelected(), isExpanded(), isLeaf(), row, false);
        }

        Component renderer = tree.getCellRenderer()
            .getTreeCellRendererComponent(tree, value, isSelected(), isExpanded(), isLeaf(), row, false);

        return Items.getText(renderer, value);
    }

    @Override
    Rectangle getBounds() {
        return tree.getPathBounds(path);
    }

    @Override
    boolean isSelected() {
        return tree.isPathSelected(path);
    }

    boolean isExpanded() {
        return tree.isExpanded(path);
    }

    boolean isLeaf() {
        return tree.getModel().isLeaf(path.getLastPathComponent());
    }

    int getChildCount() {
        return tree.getModel().getChildCount(path.getLastPathComponent());
    }

    void setExpanded(boolean isExpanded) {
        if (isExpanded) {
            tree.expandPath(path);
        } else {
            tree.collapsePath(path);
        }
    }

    @Override
    void describe(Map<String, Object> node) {
        node.put("index", positions.isEmpty() ? 0 : positions.get(positions.size() - 1));
        node.put("expanded", isExpanded());
        node.put("leaf", isLeaf());
    }

    /** The children of an open node. A closed node lists none, as on the screen. */
    @Override
    List<TreeItem> getChildren() {
        List<TreeItem> children = new ArrayList<>();

        if (!isExpanded()) {
            return children;
        }

        for (int i = 0; i < getChildCount(); i++) {
            TreeItem child = getChild(i);

            if (listed == null || listed.contains(child.path)) {
                children.add(child);
            }
        }

        return children;
    }

    @Override
    Rectangle reveal() {
        // Opens the parents too, because a node of a closed folder has no place.
        tree.makeVisible(path);
        Rectangle bounds = getBounds();

        if (bounds != null) {
            tree.scrollRectToVisible(bounds);
        }

        return bounds;
    }

    // Creates the node at a position below this one.
    private TreeItem getChild(int position) {
        List<Integer> childPositions = new ArrayList<>(positions);
        childPositions.add(position);
        Object child = tree.getModel().getChild(path.getLastPathComponent(), position);

        return new TreeItem(tree, path.pathByAddingChild(child), childPositions, listed);
    }

    // A tree can be without a model or without a root.
    private static TreeItem newRoot(JTree tree, Set<TreePath> listed) {
        Object root = tree.getModel() == null ? null : tree.getModel().getRoot();

        return root == null ? null : new TreeItem(tree, new TreePath(root), new ArrayList<>(), listed);
    }

    /** The nodes on the screen and the folders around them. */
    private static Set<TreePath> getVisiblePaths(JTree tree) {
        Set<TreePath> paths = new HashSet<>();
        Rectangle visible = tree.getVisibleRect();

        if (visible.isEmpty()) {
            return paths;
        }

        int first = tree.getClosestRowForLocation(visible.x, visible.y);
        int last = tree.getClosestRowForLocation(visible.x, visible.y + visible.height - 1);

        for (int i = first; i >= 0 && i <= last; i++) {
            for (TreePath path = tree.getPathForRow(i); path != null && paths.add(path); path = path.getParentPath()) {
                // The loop itself adds the parents until one is already there.
            }
        }

        return paths;
    }
}
