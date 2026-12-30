package g4.swing.engine;

import java.awt.Component;
import java.awt.Point;
import java.awt.Rectangle;
import java.util.ArrayList;
import java.util.Collections;
import java.util.List;
import java.util.Map;
import javax.swing.JTable;
import javax.swing.table.JTableHeader;

/**
 * The rows, cells and column headers of a table.
 *
 * <p>A path uses the order the user sees. A reference uses the order of the data, so it still names the same record
 * after the user sorts the table or moves a column.</p>
 */
final class TableItems {
    // Holds only static members, so nobody creates one.
    private TableItems() {
    }

    // Returns the rows, and only the visible ones of a very large table.
    static List<Row> getRows(JTable table) {
        int first = 0;
        int last = table.getRowCount() - 1;

        if (isPartial(table)) {
            Rectangle visible = table.getVisibleRect();
            int end = table.rowAtPoint(new Point(0, visible.y + Math.max(visible.height - 1, 0)));
            first = Math.max(table.rowAtPoint(new Point(0, visible.y)), 0);
            last = visible.isEmpty() ? -1 : end < 0 ? last : end;
        }

        List<Row> rows = new ArrayList<>();

        for (int i = first; i <= last; i++) {
            rows.add(new Row(table, i));
        }

        return rows;
    }

    // Returns the columns in the order on the screen, which a person can change.
    static List<Column> getColumns(JTableHeader header) {
        List<Column> columns = new ArrayList<>();

        for (int i = 0; i < header.getColumnModel().getColumnCount(); i++) {
            columns.add(new Column(header, i));
        }

        return columns;
    }

    // Tells whether the table is too large to list all of it.
    static boolean isPartial(JTable table) {
        return (long) table.getRowCount() * table.getColumnCount() > Items.MAXIMUM_ITEMS;
    }

    /** Finds a row by one position of the model, or a cell by two. */
    static Item resolve(JTable table, List<Integer> positions) {
        if (positions.isEmpty() || positions.size() > 2) {
            return null;
        }

        // A row of the model that a filter hides has no place in the view.
        int modelRow = positions.get(0);
        boolean isMissing = modelRow < 0 || modelRow >= table.getModel().getRowCount();
        int row = isMissing ? -1 : table.convertRowIndexToView(modelRow);

        if (row < 0) {
            return null;
        }

        if (positions.size() == 1) {
            return new Row(table, row);
        }

        int column = table.convertColumnIndexToView(positions.get(1));

        return column < 0 ? null : new Cell(table, row, column);
    }

    // Finds a column by its place in the model, which stays when a person moves the column.
    static Item resolve(JTableHeader header, List<Integer> positions) {
        for (Column column : getColumns(header)) {
            if (positions.size() == 1 && positions.get(0) == column.getModelIndex()) {
                return column;
            }
        }

        return null;
    }

    // Returns the cell under a point, or null behind the last one.
    static Cell getCellAt(JTable table, Point point) {
        int row = table.rowAtPoint(point);
        int column = table.columnAtPoint(point);

        return row < 0 || column < 0 ? null : new Cell(table, row, column);
    }

    /** One row. A click selects it and touches no cell, because a cell can be a check box or a button. */
    static final class Row extends Item {
        private final JTable table;
        private final int row;

        Row(JTable table, int row) {
            super(table);
            this.table = table;
            this.row = row;
        }

        @Override
        String getKey() {
            return "row." + table.convertRowIndexToModel(row);
        }

        @Override
        int getIndex() {
            return row;
        }

        @Override
        String getType() {
            return "Row";
        }

        @Override
        String getPath() {
            return "/Row[" + row + "]";
        }

        @Override
        String getText() {
            return null;
        }

        @Override
        Rectangle getBounds() {
            Rectangle bounds = table.getCellRect(row, 0, true);

            return new Rectangle(0, bounds.y, table.getWidth(), bounds.height);
        }

        @Override
        boolean isSelected() {
            return table.isRowSelected(row);
        }

        @Override
        void describe(Map<String, Object> node) {
            node.put("index", row);
        }

        @Override
        List<Cell> getChildren() {
            List<Cell> cells = new ArrayList<>();

            for (int i = 0; i < table.getColumnCount(); i++) {
                cells.add(new Cell(table, row, i));
            }

            return cells;
        }

        @Override
        Rectangle reveal() {
            // Keep the horizontal position, because a row is as wide as the whole table.
            Rectangle visible = table.getVisibleRect();
            Rectangle bounds = getBounds();
            table.scrollRectToVisible(new Rectangle(visible.x, bounds.y, Math.max(visible.width, 1), bounds.height));

            return bounds;
        }

        @Override
        void select() {
            reveal();
            table.changeSelection(row, Math.max(table.getSelectedColumn(), 0), false, false);
        }

        @Override
        boolean isPainted() {
            return false;
        }
    }

    /** One cell. */
    static final class Cell extends Item {
        final JTable table;
        final int row;
        final int column;

        Cell(JTable table, int row, int column) {
            super(table);
            this.table = table;
            this.row = row;
            this.column = column;
        }

        @Override
        String getKey() {
            return "cell." + table.convertRowIndexToModel(row) + "." + table.convertColumnIndexToModel(column);
        }

        @Override
        int getIndex() {
            return column;
        }

        @Override
        String getType() {
            return "Cell";
        }

        @Override
        String getPath() {
            return "/Row[" + row + "]/Cell[" + column + "]";
        }

        @Override
        String getText() {
            Component renderer = table.prepareRenderer(table.getCellRenderer(row, column), row, column);

            return Items.getText(renderer, table.getValueAt(row, column));
        }

        /**
         * The way from the table to this cell. A row is named by a text that no other row has in the same column, so
         * the locator still finds the record after sorting.
         */
        String getLocator() {
            Map<String, String> where = getRowTexts(table, row, -1);
            String condition = "@index='" + row + "'";

            for (Map.Entry<String, String> entry : where.entrySet()) {
                condition = "Cell[@column=" + Locators.quote(entry.getKey()) + " and @text="
                    + Locators.quote(entry.getValue()) + "]";
            }

            String header = getColumnText(table, column);
            boolean isNamed = Locators.isUsable(header) && isOnlyColumn(table, header);

            return "/Row[" + condition + "]/Cell["
                + (isNamed ? "@column=" + Locators.quote(header) : "@index='" + column + "'") + "]";
        }

        @Override
        Rectangle getBounds() {
            return table.getCellRect(row, column, false);
        }

        @Override
        boolean isSelected() {
            return table.isCellSelected(row, column);
        }

        @Override
        void describe(Map<String, Object> node) {
            node.put("index", column);
            node.put("column", getColumnText(table, column));
            node.put("editable", table.isCellEditable(row, column));
        }

        @Override
        Rectangle reveal() {
            table.scrollRectToVisible(table.getCellRect(row, column, true));

            return getBounds();
        }
    }

    /** One column header. A click sorts, when the table can be sorted. */
    static final class Column extends Item {
        private final JTableHeader header;
        private final int column;

        Column(JTableHeader header, int column) {
            super(header);
            this.header = header;
            this.column = column;
        }

        int getModelIndex() {
            return header.getColumnModel().getColumn(column).getModelIndex();
        }

        @Override
        String getKey() {
            return "column." + getModelIndex();
        }

        @Override
        int getIndex() {
            return column;
        }

        @Override
        String getType() {
            return "Column";
        }

        @Override
        String getPath() {
            return "/Column[" + column + "]";
        }

        @Override
        String getText() {
            Object value = header.getColumnModel().getColumn(column).getHeaderValue();

            return value == null ? "" : value.toString();
        }

        @Override
        Rectangle getBounds() {
            return header.getHeaderRect(column);
        }

        @Override
        boolean isSelected() {
            return header.getColumnModel().getSelectionModel().isSelectedIndex(column);
        }

        @Override
        void describe(Map<String, Object> node) {
            node.put("index", column);
        }

        @Override
        Rectangle reveal() {
            Rectangle bounds = getBounds();
            JTable table = header.getTable();

            // The header follows the table, so the table is what has to scroll.
            if (table != null) {
                int top = table.getVisibleRect().y;
                table.scrollRectToVisible(new Rectangle(bounds.x, top, bounds.width, 1));
            }

            return bounds;
        }
    }

    /**
     * The header and the text of the first column that tells the row apart, or nothing when no column does. A large
     * table is not searched, because the user waits meanwhile.
     *
     * @param excluded the column that must not be used, because its text is about to change, or -1
     */
    static Map<String, String> getRowTexts(JTable table, int row, int excluded) {
        for (int column = 0; column < table.getColumnCount() && !isPartial(table); column++) {
            String header = getColumnText(table, column);
            String text = column == excluded ? null : new Cell(table, row, column).getText();

            if (!Locators.isUsable(text) || !Locators.isUsable(header) || !isOnlyColumn(table, header)) {
                continue;
            }

            int count = 0;

            for (int i = 0; i < table.getRowCount() && count < 2; i++) {
                count += text.equals(new Cell(table, i, column).getText()) ? 1 : 0;
            }

            if (count == 1) {
                return Collections.singletonMap(header, text);
            }
        }

        return Collections.emptyMap();
    }

    // Tells whether the header names one column only.
    static boolean isOnlyColumn(JTable table, String header) {
        int count = 0;

        for (int i = 0; i < table.getColumnCount(); i++) {
            count += header.equals(getColumnText(table, i)) ? 1 : 0;
        }

        return count == 1;
    }

    /** The header text of a column in the order the user sees. */
    static String getColumnText(JTable table, int column) {
        Object value = table.getColumnModel().getColumn(column).getHeaderValue();

        return value == null ? "" : value.toString();
    }
}
