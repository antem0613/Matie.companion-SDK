using UnityEditor;
using UnityEditor.Search;
using UnityEngine;
using UnityEngine.UIElements;

public class CompanionSDK_Exporter : EditorWindow
{
    [SerializeField]
    private VisualTreeAsset m_VisualTreeAsset = default;

    [SerializeField] VisualTreeAsset m_ErrorItem;

    VisualElement m_ErrorListContainer;

    public enum ErrorLevel{
        Safe,
        Warning,
        Critical
    }

    public struct ErrorContent
    {
        public string message;
        public ErrorLevel level;

        public ErrorContent(string _message, ErrorLevel _level){
            message = _message;
            level = _level;
        }
    }


    [MenuItem("Matie.companion/Matie-CompanionSDK")]
    public static void ShowExample()
    {
        CompanionSDK_Exporter wnd = GetWindow<CompanionSDK_Exporter>();
        wnd.titleContent = new GUIContent("CompanionSDK_Exporter");
    }

    public void CreateGUI()
    {
        // Each editor window contains a root VisualElement object
        VisualElement root = rootVisualElement;

        // Instantiate UXML
        VisualElement labelFromUXML = m_VisualTreeAsset.Instantiate();
        root.Add(labelFromUXML);

        ObjectField targetField = root.Q<ObjectField>("target-model-field");

        m_ErrorListContainer = root.Q<VisualElement>("errorlist-container");

        AddErrorLog(new ErrorContent("エラーのテスト", ErrorLevel.Safe));

        AddErrorLog(new ErrorContent("エクスポートボタンは実装されていません", ErrorLevel.Warning));

        AddErrorLog(new ErrorContent("キャラクターのデータが見つかりません",ErrorLevel.Critical));
    }

    void AddErrorLog(ErrorContent error){
        if (m_ErrorListContainer == null || m_ErrorItem == null) return;

        VisualElement newErrorItem = m_ErrorItem.Instantiate();

        Image levelImage = newErrorItem.Q<Image>("error-level");
        Label messageLabel = newErrorItem.Q<Label>("error-message");

        if(messageLabel != null){
            messageLabel.text = error.message;
        }

        if(levelImage  != null){
            switch (error.level)
            {
                case ErrorLevel.Safe:
                    levelImage.tintColor = Color.green;
                    break;
                case ErrorLevel.Warning:
                    levelImage.tintColor = Color.yellow;
                    break;
                case ErrorLevel.Critical:
                    levelImage.tintColor = Color.red;
                    break;
                default:
                    levelImage.tintColor = Color.white;
                    break;
            }
        }
        
        m_ErrorListContainer.Add(newErrorItem);
    }
}
