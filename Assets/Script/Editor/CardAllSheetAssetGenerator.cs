using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

public static class CardAllSheetAssetGenerator
{
    private const string SourceAssetPath = "Assets/CardAllSheet.asset";
    private const string OutputFolderRootPath = "Assets/CardAssets/Cards";

    [MenuItem("Tools/Card System/Card Sheet Generator")]
    public static void OpenWindow()
    {
        CardAllSheetAssetGeneratorWindow.Open();
    }

    [MenuItem("Tools/Card System/Generate Cards From CardAllSheet")]
    public static void OpenWindowFromLegacyMenu()
    {
        OpenWindow();
    }

    public static GenerationSummary GenerateCards(ScriptableObject cardSheetAsset)
    {
        if (cardSheetAsset == null)
        {
            Debug.LogError("Card sheet asset is null.");
            return GenerationSummary.Empty;
        }

        if (!CardSheetReflectionUtility.TryGetRows(cardSheetAsset, out IList rows))
        {
            Debug.LogError("Selected asset is not a supported card sheet: " + cardSheetAsset.name);
            return GenerationSummary.Empty;
        }

        string outputFolderPath = GetOutputFolderPath(cardSheetAsset);
        EnsureFolder(outputFolderPath);

        int createdCount = 0;
        int updatedCount = 0;

        for (int i = 0; i < rows.Count; i++)
        {
            if (!CardSheetReflectionUtility.TryGetRowData(rows[i], out CardSheetRowData rowData) || rowData.Id <= 0)
            {
                continue;
            }

            string assetPath = GetCardAssetPath(cardSheetAsset, rowData);
            string existingAssetPath = FindExistingCardAssetPath(cardSheetAsset, rowData.Id);
            if (!string.IsNullOrEmpty(existingAssetPath))
            {
                assetPath = existingAssetPath;
            }

            CardDataBase cardData = AssetDatabase.LoadAssetAtPath<CardDataBase>(assetPath);

            if (cardData == null)
            {
                cardData = ScriptableObject.CreateInstance<CardDataBase>();
                AssetDatabase.CreateAsset(cardData, assetPath);
                createdCount++;
            }
            else
            {
                updatedCount++;
            }

            ApplyEntity(cardData, cardSheetAsset, rowData);
            EditorUtility.SetDirty(cardData);

            string targetAssetPath = GetCardAssetPath(cardSheetAsset, rowData);
            if (assetPath != targetAssetPath && AssetDatabase.LoadAssetAtPath<CardDataBase>(targetAssetPath) == null)
            {
                AssetDatabase.MoveAsset(assetPath, targetAssetPath);
            }
        }

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        Debug.Log(
            "Generate cards finished for sheet '" + cardSheetAsset.name + "'. Created: " + createdCount +
            ", Updated: " + updatedCount + ", Output: " + outputFolderPath);

        return new GenerationSummary(createdCount, updatedCount, outputFolderPath);
    }

    private static void ApplyEntity(CardDataBase cardData, ScriptableObject cardSheetAsset, CardSheetRowData rowData)
    {
        cardData.cardSheetAsset = cardSheetAsset;
        cardData.id = rowData.Id;
        cardData.Cradname = rowData.Name;
        cardData.effect = rowData.Effect;
        cardData.cost = rowData.Cost;
        cardData.cardType = ConvertToCardType(rowData.Type);
        cardData.price = rowData.Price;
    }

    private static CardType ConvertToCardType(int sheetType)
    {
        int enumIndex = sheetType - 1;
        if (Enum.IsDefined(typeof(CardType), enumIndex))
        {
            return (CardType)enumIndex;
        }

        Debug.LogWarning("Unknown card type value in selected sheet: " + sheetType + ". Use Mage instead.");
        return CardType.Mage;
    }

    private static string GetCardAssetPath(ScriptableObject cardSheetAsset, CardSheetRowData rowData)
    {
        string safeName = MakeSafeFileName(rowData.Name);
        return GetOutputFolderPath(cardSheetAsset) + "/Card_" + rowData.Id + "_" + safeName + ".asset";
    }

    private static string FindExistingCardAssetPath(ScriptableObject cardSheetAsset, int id)
    {
        string[] guids = AssetDatabase.FindAssets("t:CardDataBase", new[] { OutputFolderRootPath });
        string fallbackPath = null;

        for (int i = 0; i < guids.Length; i++)
        {
            string assetPath = AssetDatabase.GUIDToAssetPath(guids[i]);
            CardDataBase cardData = AssetDatabase.LoadAssetAtPath<CardDataBase>(assetPath);
            if (cardData == null || cardData.id != id)
            {
                continue;
            }

            if (cardData.cardSheetAsset == cardSheetAsset)
            {
                return assetPath;
            }

            if (fallbackPath == null && cardData.cardSheetAsset == null)
            {
                fallbackPath = assetPath;
            }
        }

        return fallbackPath;
    }

    private static string GetOutputFolderPath(ScriptableObject cardSheetAsset)
    {
        string sheetFolderName = cardSheetAsset == null ? "Default" : MakeSafeFileName(cardSheetAsset.name);
        return OutputFolderRootPath + "/" + sheetFolderName;
    }

    public static ScriptableObject[] FindAllSheets()
    {
        List<ScriptableObject> sheets = new List<ScriptableObject>();
        string[] guids = AssetDatabase.FindAssets("t:ScriptableObject");
        for (int i = 0; i < guids.Length; i++)
        {
            string assetPath = AssetDatabase.GUIDToAssetPath(guids[i]);
            ScriptableObject sheetAsset = AssetDatabase.LoadAssetAtPath<ScriptableObject>(assetPath);
            if (sheetAsset != null && CardSheetReflectionUtility.IsSupportedSheet(sheetAsset))
            {
                sheets.Add(sheetAsset);
            }
        }

        return sheets.ToArray();
    }

    public static ScriptableObject LoadDefaultSheet()
    {
        ScriptableObject defaultSheet = AssetDatabase.LoadAssetAtPath<ScriptableObject>(SourceAssetPath);
        if (CardSheetReflectionUtility.IsSupportedSheet(defaultSheet))
        {
            return defaultSheet;
        }

        ScriptableObject[] sheets = FindAllSheets();
        for (int i = 0; i < sheets.Length; i++)
        {
            if (sheets[i] != null)
            {
                return sheets[i];
            }
        }

        return null;
    }

    private static string MakeSafeFileName(string fileName)
    {
        if (string.IsNullOrEmpty(fileName))
        {
            return "Unnamed";
        }

        string safeName = fileName;
        char[] invalidChars = Path.GetInvalidFileNameChars();
        for (int i = 0; i < invalidChars.Length; i++)
        {
            safeName = safeName.Replace(invalidChars[i], '_');
        }

        return safeName;
    }

    private static void EnsureFolder(string folderPath)
    {
        string[] folders = folderPath.Split('/');
        string currentPath = folders[0];

        for (int i = 1; i < folders.Length; i++)
        {
            string nextPath = currentPath + "/" + folders[i];
            if (!AssetDatabase.IsValidFolder(nextPath))
            {
                AssetDatabase.CreateFolder(currentPath, folders[i]);
            }

            currentPath = nextPath;
        }
    }

    public struct GenerationSummary
    {
        public static readonly GenerationSummary Empty = new GenerationSummary(0, 0, string.Empty);

        public readonly int CreatedCount;
        public readonly int UpdatedCount;
        public readonly string OutputFolderPath;

        public GenerationSummary(int createdCount, int updatedCount, string outputFolderPath)
        {
            CreatedCount = createdCount;
            UpdatedCount = updatedCount;
            OutputFolderPath = outputFolderPath;
        }
    }
}

public class CardAllSheetAssetGeneratorWindow : EditorWindow
{
    private const float WindowWidth = 500f;
    private const float WindowHeight = 250f;

    private ScriptableObject[] availableSheets = new ScriptableObject[0];
    private string[] availableSheetOptions = new string[0];
    private ScriptableObject selectedSheet;
    private Vector2 scrollPosition;

    public static void Open()
    {
        CardAllSheetAssetGeneratorWindow window = CreateInstance<CardAllSheetAssetGeneratorWindow>();
        window.titleContent = new GUIContent("Card Generator");
        window.minSize = new Vector2(WindowWidth, WindowHeight);
        window.position = new Rect(200f, 200f, WindowWidth, WindowHeight);
        window.ShowUtility();
    }

    private void OnEnable()
    {
        RefreshSheets();
    }

    private void OnGUI()
    {
        EditorGUILayout.Space();
        EditorGUILayout.LabelField("Card Sheet Generator", EditorStyles.boldLabel);
        EditorGUILayout.HelpBox("Select a supported card sheet asset. Any ScriptableObject with a CardSheet list and id/name/effect/cost/type/price fields will work.", MessageType.Info);

        selectedSheet = (ScriptableObject)EditorGUILayout.ObjectField("Card Sheet", selectedSheet, typeof(ScriptableObject), false);

        if (selectedSheet != null && !CardSheetReflectionUtility.IsSupportedSheet(selectedSheet))
        {
            EditorGUILayout.HelpBox("The selected asset is not a supported card sheet.", MessageType.Warning);
        }

        if (availableSheets.Length > 0)
        {
            int selectedIndex = GetSelectedIndex();
            int popupIndex = EditorGUILayout.Popup("Detected Sheets", selectedIndex, availableSheetOptions);
            if (popupIndex >= 0 && popupIndex < availableSheets.Length)
            {
                selectedSheet = availableSheets[popupIndex];
            }
        }
        else
        {
            EditorGUILayout.HelpBox("No supported card sheet assets were found in the project.", MessageType.Warning);
        }

        EditorGUILayout.BeginHorizontal();
        try
        {
            if (GUILayout.Button("Refresh Sheets", GUILayout.Height(24f)))
            {
                RefreshSheets();
            }

            GUI.enabled = selectedSheet != null;
            if (GUILayout.Button("Ping Asset", GUILayout.Height(24f)))
            {
                EditorGUIUtility.PingObject(selectedSheet);
            }
            GUI.enabled = true;
        }
        finally
        {
            EditorGUILayout.EndHorizontal();
        }

        DrawSelectionInfo();

        EditorGUILayout.Space();
        GUI.enabled = selectedSheet != null && CardSheetReflectionUtility.IsSupportedSheet(selectedSheet);
        if (GUILayout.Button("Generate Cards", GUILayout.Height(32f)))
        {
            CardAllSheetAssetGenerator.GenerationSummary summary = CardAllSheetAssetGenerator.GenerateCards(selectedSheet);
            EditorUtility.DisplayDialog(
                "Card Generation Complete",
                "Sheet: " + selectedSheet.name + "\nCreated: " + summary.CreatedCount + "\nUpdated: " +
                summary.UpdatedCount + "\nOutput: " + summary.OutputFolderPath,
                "OK");
        }
        GUI.enabled = true;
    }

    private void DrawSelectionInfo()
    {
        scrollPosition = EditorGUILayout.BeginScrollView(scrollPosition, GUILayout.Height(72f));

        if (selectedSheet == null)
        {
            EditorGUILayout.LabelField("Selected Sheet", "None");
            EditorGUILayout.EndScrollView();
            return;
        }

        string assetPath = AssetDatabase.GetAssetPath(selectedSheet);
        int rowCount = 0;
        if (CardSheetReflectionUtility.TryGetRows(selectedSheet, out IList rows))
        {
            rowCount = rows.Count;
        }

        EditorGUILayout.LabelField("Selected Sheet", selectedSheet.name);
        EditorGUILayout.LabelField("Sheet Type", selectedSheet.GetType().Name);
        EditorGUILayout.LabelField("Asset Path", assetPath);
        EditorGUILayout.LabelField("Rows", rowCount.ToString());
        EditorGUILayout.LabelField("Output Folder", "Assets/CardAssets/Cards/" + MakeSafeSheetName(selectedSheet.name));

        EditorGUILayout.EndScrollView();
    }

    private void RefreshSheets()
    {
        availableSheets = CardAllSheetAssetGenerator.FindAllSheets();
        availableSheetOptions = new string[availableSheets.Length];

        for (int i = 0; i < availableSheets.Length; i++)
        {
            ScriptableObject sheet = availableSheets[i];
            string assetPath = sheet == null ? "Missing" : AssetDatabase.GetAssetPath(sheet);
            string sheetTypeName = sheet == null ? "Missing" : sheet.GetType().Name;
            availableSheetOptions[i] = sheet == null ? "Missing" : sheet.name + " [" + sheetTypeName + "] (" + assetPath + ")";
        }

        if (selectedSheet == null)
        {
            selectedSheet = CardAllSheetAssetGenerator.LoadDefaultSheet();
        }
    }

    private int GetSelectedIndex()
    {
        for (int i = 0; i < availableSheets.Length; i++)
        {
            if (availableSheets[i] == selectedSheet)
            {
                return i;
            }
        }

        return 0;
    }

    private static string MakeSafeSheetName(string sheetName)
    {
        if (string.IsNullOrEmpty(sheetName))
        {
            return "Default";
        }

        char[] invalidChars = Path.GetInvalidFileNameChars();
        string safeName = sheetName;
        for (int i = 0; i < invalidChars.Length; i++)
        {
            safeName = safeName.Replace(invalidChars[i], '_');
        }

        return safeName;
    }
}
