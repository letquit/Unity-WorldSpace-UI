using System;
using TMPro;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.UI;
using UnityUtils;

/// <summary>
/// 敌人世界空间 UI 控制器：管理近距离交互时的 UI 呈现与多系统联动。
/// 
/// 💡 沉浸式交互的核心范式：
///   UI 出现 = 视觉聚焦 + 相机重构图 + AI 行为暂停 + 玩家输入接管
///   这四个维度在本类中被统一编排，确保玩家进入交互时获得一致的沉浸感，
///   而非割裂的"弹窗"体验。
/// </summary>
[DisallowMultipleComponent]
public class EnemyWorldUI : MonoBehaviour
{
    /// <summary>
    /// 朝向策略枚举：决定 UI 在世界空间中的面向行为。
    /// Camera: 始终面向相机，保证可读性最佳（适合信息面板）
    /// Player: 面向玩家角色，增强对话临场感（适合 NPC 对话框）
    /// Hybrid: 面向相机水平投影方向，兼顾可读性与地面锚定感
    /// </summary>
    public enum FacingTarget { Camera, Player, Hybrid }
    
    [Header("References")] 
    public Canvas canvas;
    public TMP_Dropdown dropdown;
    public Button button;

    [Header("Behavior")] 
    public Transform player;
    public Camera uiCamera;
    [Min(0f)] public float triggerRadius = 5f;
    public FacingTarget faceTarget = FacingTarget.Camera;
    public string[] dropdownOptions = { "Talk", "Trade", "Inspect" };

    [Header("Cinemachine")] 
    /// <summary>
    /// 交互期间禁用玩家视角控制，防止相机旋转导致 UI 脱离视野或穿模。
    /// 这是 World Space UI 交互体验的关键保障。
    /// </summary>
    public CinemachineInputAxisController inputAxisController;
    
    [Header("Group Easing")]
    /// <summary>
    /// Cinemachine Target Group 成员引用：
    /// UI 激活时将自身加入目标组并提升权重，使相机自动调整构图以包含 UI；
    /// UI 隐藏时权重归零，相机平滑回归原始构图。
    /// 这实现了"UI 驱动相机"的反向联动，而非传统的"相机裁剪 UI"。
    /// </summary>
    public CinemachineTargetGroup targetGroup;
    [Min(0f)] public float groupWeight = 0.25f;
    [Min(0f)] public float groupRadius = 0.5f;
    
    // SmoothDamp 状态变量：实现权重/半径/透明度的帧率无关平滑过渡
    private float targetWeight, currentWeight, weightVelocity;
    private float targetRadius, currentRadius, radiusVelocity;
    private int targetGroupIndex = -1;

    [Header("UI Fade")] 
    private CanvasGroup canvasGroup;
    /// <summary>
    /// 延迟隐藏标志：确保淡出动画完全结束后才执行真正的隐藏与系统恢复。
    /// 避免 UI 在淡出中途被截断导致的视觉突兀。
    /// </summary>
    private bool pendingHide;
    public float fadeSmoothTime = 0.2f;
    private float targetAlpha, currentAlpha, alphaVelocity;

    private SphereCollider trigger;
    private EnemyMover mover;

    /// <summary>缓存当前朝向策略委托，避免每帧 switch 分支判断。</summary>
    private Action targetAction;

    private void Start()
    {
        if (!player) player = GameObject.FindGameObjectWithTag("Player").transform;
        if (!uiCamera) uiCamera = Camera.main;

        // 动态创建触发器：基于配置的 triggerRadius 自动生成检测范围
        trigger = gameObject.GetOrAdd<SphereCollider>();
        trigger.isTrigger = true;
        trigger.radius = triggerRadius;
        
        mover = gameObject.GetOrAdd<EnemyMover>();
        
        UpdateTargetAction();
    }

    /// <summary>根据配置更新朝向策略委托，支持运行时动态切换。</summary>
    private void UpdateTargetAction()
    {
        targetAction = faceTarget switch
        {
            FacingTarget.Camera => FaceCamera,
            FacingTarget.Player => FacePlayer,
            FacingTarget.Hybrid => FaceHybrid,
            _ => null
        };
    }

    private void Update()
    {
        UpdateTargetAction();

        // ─── Cinemachine 目标组平滑过渡 ───
        // 使用权重和半径的 SmoothDamp 实现相机构图的渐进式调整，
        // 避免 UI 出现/消失时相机突然跳切
        if (targetGroup && canvas)
        {
            currentWeight = Mathf.SmoothDamp(currentWeight, targetWeight, ref weightVelocity, 0.25f);
            currentRadius = Mathf.SmoothDamp(currentRadius, targetRadius, ref radiusVelocity, 0.25f);
            ApplyGroupInfluence(currentWeight, currentRadius);
        }

        // ─── CanvasGroup 透明度与交互状态同步 ───
        // 透明度 > 0.5 时才允许交互，防止半透明状态下误触
        if (canvasGroup)
        {
            currentAlpha = Mathf.SmoothDamp(currentAlpha, targetAlpha, ref alphaVelocity, fadeSmoothTime);
            canvasGroup.alpha = currentAlpha;

            bool interact = currentAlpha > 0.5f;
            canvasGroup.interactable = interact;
            canvasGroup.blocksRaycasts = interact;
        }

        // ─── 延迟隐藏完成检测 ───
        // 仅在淡出动画实质完成后才恢复游戏系统状态
        if (pendingHide)
        {
            bool alphaDone = !canvasGroup || currentAlpha <= 0.01f || Mathf.Approximately(currentAlpha, 0f);

            if (alphaDone)
            {
                canvas.gameObject.SetActive(false);
                mover.Resume();                    // 恢复 AI 移动
                inputAxisController.enabled = true; // 恢复玩家视角控制
                pendingHide = false;
            } 
        }
    }

    /// <summary>
    /// 面向玩家（Y轴锁定）：
    /// ProjectOnPlane 移除垂直分量，确保 UI 始终竖直站立，
    /// 避免因玩家位于高处/低处导致 UI 倾斜变形。
    /// </summary>
    private void FacePlayer()
    {
        if (!canvas || !player) return;
        var toPlayer = canvas.transform.position - player.position;
        var flat = Vector3.ProjectOnPlane(toPlayer, Vector3.up);
        if (flat.sqrMagnitude <= Vector3.kEpsilon) return;
        canvas.transform.rotation = Quaternion.LookRotation(flat, Vector3.up);
    }
    
    /// <summary>
    /// 混合朝向（相机水平投影）：
    /// 取相机前向的水平分量作为面向方向，
    /// 既保证 UI 大致朝向观察者，又避免相机俯仰角导致 UI 翻转。
    /// 适合需要"地面锚定感"的信息展示。
    /// </summary>
    private void FaceHybrid()
    {
        if (!canvas || !uiCamera) return;
        var camFwdFlat = Vector3.ProjectOnPlane(uiCamera.transform.forward, Vector3.up);
        if (camFwdFlat.sqrMagnitude <= Vector3.kEpsilon) return;
        canvas.transform.rotation = Quaternion.LookRotation(camFwdFlat, Vector3.up);
    }
    
    /// <summary>纯相机朝向：最大化可读性，适合文字密集的交互面板。</summary>
    private void FaceCamera()
    {
        if (!canvas || !uiCamera) return;
        var toCam = canvas.transform.position - uiCamera.transform.position;
        canvas.transform.rotation = Quaternion.LookRotation(toCam, Vector3.up);
    }

    /// <summary>
    /// LateUpdate 执行朝向更新：
    /// 确保在相机和角色 Transform 全部更新完毕后再计算朝向，
    /// 避免一帧延迟导致的 UI 抖动。
    /// </summary>
    private void LateUpdate()
    {
        if (canvas.gameObject.activeSelf) targetAction?.Invoke();
    }

    private void OnTriggerEnter(Collider other)
    {
        if (!other.CompareTag("Player")) return;
        ShowUI();
    }
    
    private void OnTriggerExit(Collider other)
    {
        if (!other.CompareTag("Player")) return;
        HideUI();
    }

    /// <summary>
    /// 应用目标组影响：
    /// 通过修改 TargetGroup 成员的 Weight 和 Radius 实现相机构图联动。
    /// 缓存 targetGroupIndex 避免每帧 FindMember 查找开销。
    /// </summary>
    private void ApplyGroupInfluence(float weight, float radius)
    {
        if (!targetGroup) return;

        int idx = targetGroupIndex >= 0 ? targetGroupIndex : targetGroup.FindMember(canvas.transform);
        if (idx < 0) return;

        var targets = targetGroup.Targets;
        var t = targets[idx];
        t.Weight = weight;
        t.Radius = radius;
        targets[idx] = t;
        targetGroup.Targets = targets; // 结构体数组需整体回写
        
        targetGroupIndex = idx;
    }
    
    /// <summary>
    /// 显示 UI：激活所有沉浸式交互子系统。
    /// 顺序：Canvas → AI暂停 → 输入接管 → 目标组权重 → 透明度
    /// </summary>
    private void ShowUI()
    {
        canvas.gameObject.SetActive(true);
        mover.Pause();                     // 暂停 AI 移动，营造"驻足交谈"感
        inputAxisController.enabled = false; // 锁定视角，聚焦 UI
        targetWeight = groupWeight;        // 相机开始纳入 UI 构图
        targetRadius = groupRadius;
        targetAlpha = 1f;                  // 开始淡入
    }
    
    /// <summary>
    /// 隐藏 UI：启动渐隐流程，实际清理延迟到淡出完成。
    /// 不直接 SetActive(false)，保证过渡动画完整性。
    /// </summary>
    private void HideUI()
    {
        targetWeight = 0f;
        targetRadius = 0f;
        targetAlpha = 0f;
        pendingHide = true;
    }

    /// <summary>
    /// OnEnable 初始化：确保每次启用时 UI 处于干净的初始状态。
    /// 包括 WorldSpace 配置、下拉列表修复、事件绑定重置等。
    /// </summary>
    private void OnEnable()
    {
        if (!canvas)
        {
            Debug.LogError("[EnemyEmbeddedUI] Canvas reference missing.", this);
            return;
        }

        // 强制 World Space 渲染模式
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.worldCamera = uiCamera;
        canvas.gameObject.SetActive(false);
        if (!canvasGroup) canvas.TryGetComponent(out canvasGroup);

        // 初始化淡出状态
        if (canvasGroup)
        {
            currentAlpha = targetAlpha = 0f;
            alphaVelocity = 0f;
            canvasGroup.alpha = 0f;
            canvasGroup.interactable = false;
            canvasGroup.blocksRaycasts = false;
        }

        // 下拉列表 World Space 适配与选项初始化
        if (dropdown)
        {
            if (!dropdown.template)
            {
                dropdown.template = dropdown.transform.Find("Template") as RectTransform;
            }
            
            if (dropdown.template.gameObject.activeSelf) dropdown.template.gameObject.SetActive(false);

            // 自动注入 WorldSpace 下拉列表位置修正组件
            dropdown.gameObject.GetOrAdd<DropdownWorldSpaceFix>();

            dropdown.onValueChanged.RemoveAllListeners();
            dropdown.options.Clear();
            foreach (var o in dropdownOptions) dropdown.options.Add(new TMP_Dropdown.OptionData(o));
            dropdown.onValueChanged.AddListener(i => Debug.Log($"[{name}] {dropdown.options[i].text}"));
            dropdown.RefreshShownValue();
        }
        
        if (button)
        {
            button.onClick.RemoveAllListeners();
            button.onClick.AddListener(() => Debug.Log($"[{name}] Click me"));
        }

        // 注册到 Cinemachine Target Group，初始权重为 0
        if (targetGroup && canvas)
        {
            targetGroup.AddMember(canvas.transform, 0f, 0f);
            currentWeight = targetWeight = 0f;
            currentRadius = targetRadius = 0f;
            weightVelocity = radiusVelocity = 0f;
            targetGroupIndex = targetGroup.FindMember(canvas.transform);
        }
    }

    /// <summary>
    /// OnDisable 清理：安全移除 Target Group 成员，触发隐藏流程。
    /// 防止对象禁用后残留的目标组成员导致相机异常。
    /// </summary>
    private void OnDisable()
    {
        HideUI();

        if (targetGroup && canvas)
        {
            targetGroup.RemoveMember(canvas.transform);
            targetGroupIndex = -1;
        }
    }
}