using UnityEngine;
using TMPro;

/// <summary>
/// 修复 WorldSpace Canvas 下 TMP_Dropdown 列表始终出现在上方的问题。
/// 挂在 Dropdown 同一个 GameObject 上即可。
/// </summary>
[RequireComponent(typeof(TMP_Dropdown))]
public class DropdownWorldSpaceFix : MonoBehaviour
{
    private TMP_Dropdown dropdown;
    private RectTransform dropdownRt;

    private void Start()
    {
        dropdown = GetComponent<TMP_Dropdown>();
        dropdownRt = GetComponent<RectTransform>();
    }

    private void LateUpdate()
    {
        // 下拉列表打开时，TMP_Dropdown 会实例化一个名为 "Dropdown List" 的子物体
        Transform listTransform = transform.Find("Dropdown List");
        if (listTransform == null) return;

        var listRt = listTransform as RectTransform;

        // TMP_Dropdown 对 WorldSpace Canvas 强制 pivot = (0.5, 0)，导致列表向上展开
        // 覆盖为 (0.5, 1) 使列表从按钮底部向下展开
        listRt.pivot = new Vector2(0.5f, 1f);
        listRt.anchorMin = new Vector2(0f, 1f);
        listRt.anchorMax = new Vector2(1f, 1f);
        listRt.anchoredPosition = new Vector2(0f, -dropdownRt.rect.height);
    }
}
