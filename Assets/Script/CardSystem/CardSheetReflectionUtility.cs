using System;
using System.Collections;
using System.Reflection;
using UnityEngine;

public struct CardSheetRowData
{
    public int Id;
    public string Name;
    public string Effect;
    public int Cost;
    public int Type;
    public int Price;
}

public static class CardSheetReflectionUtility
{
    private const BindingFlags FieldFlags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    public static bool IsSupportedSheetType(Type sheetType)
    {
        if (sheetType == null || !typeof(ScriptableObject).IsAssignableFrom(sheetType))
        {
            return false;
        }

        FieldInfo cardSheetField = sheetType.GetField("CardSheet", FieldFlags);
        if (cardSheetField == null)
        {
            return false;
        }

        Type rowType = GetListElementType(cardSheetField.FieldType);
        return IsSupportedRowType(rowType);
    }

    public static bool IsSupportedSheet(ScriptableObject sheet)
    {
        IList rows;
        return sheet != null && IsSupportedSheetType(sheet.GetType()) && TryGetRows(sheet, out rows);
    }

    public static bool TryGetRows(ScriptableObject sheet, out IList rows)
    {
        rows = null;
        if (sheet == null)
        {
            return false;
        }

        FieldInfo cardSheetField = sheet.GetType().GetField("CardSheet", FieldFlags);
        if (cardSheetField == null)
        {
            return false;
        }

        rows = cardSheetField.GetValue(sheet) as IList;
        return rows != null;
    }

    public static bool TryGetRowData(object row, out CardSheetRowData rowData)
    {
        rowData = default(CardSheetRowData);
        if (row == null)
        {
            return false;
        }

        Type rowType = row.GetType();
        if (!IsSupportedRowType(rowType))
        {
            return false;
        }

        rowData.Id = GetIntField(row, "id");
        rowData.Name = GetStringField(row, "name");
        rowData.Effect = GetStringField(row, "effect");
        rowData.Cost = GetIntField(row, "cost");
        rowData.Type = GetIntField(row, "type");
        rowData.Price = GetIntField(row, "price");
        return true;
    }

    public static bool TryGetRowDataById(ScriptableObject sheet, int id, out CardSheetRowData rowData)
    {
        rowData = default(CardSheetRowData);
        if (!TryGetRows(sheet, out IList rows))
        {
            return false;
        }

        for (int i = 0; i < rows.Count; i++)
        {
            if (!TryGetRowData(rows[i], out CardSheetRowData currentRow))
            {
                continue;
            }

            if (currentRow.Id == id)
            {
                rowData = currentRow;
                return true;
            }
        }

        return false;
    }

    private static bool IsSupportedRowType(Type rowType)
    {
        return rowType != null &&
               HasField(rowType, "id", typeof(int)) &&
               HasField(rowType, "name", typeof(string)) &&
               HasField(rowType, "effect", typeof(string)) &&
               HasField(rowType, "cost", typeof(int)) &&
               HasField(rowType, "type", typeof(int)) &&
               HasField(rowType, "price", typeof(int));
    }

    private static Type GetListElementType(Type listType)
    {
        if (listType == null || !listType.IsGenericType)
        {
            return null;
        }

        Type genericType = listType.GetGenericTypeDefinition();
        if (genericType != typeof(System.Collections.Generic.List<>))
        {
            return null;
        }

        Type[] arguments = listType.GetGenericArguments();
        return arguments.Length == 1 ? arguments[0] : null;
    }

    private static bool HasField(Type type, string fieldName, Type expectedFieldType)
    {
        FieldInfo fieldInfo = type.GetField(fieldName, FieldFlags);
        return fieldInfo != null && fieldInfo.FieldType == expectedFieldType;
    }

    private static int GetIntField(object instance, string fieldName)
    {
        FieldInfo fieldInfo = instance.GetType().GetField(fieldName, FieldFlags);
        return fieldInfo == null ? 0 : (int)fieldInfo.GetValue(instance);
    }

    private static string GetStringField(object instance, string fieldName)
    {
        FieldInfo fieldInfo = instance.GetType().GetField(fieldName, FieldFlags);
        return fieldInfo == null ? string.Empty : (string)fieldInfo.GetValue(instance);
    }
}
