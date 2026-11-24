using UnityEngine;
using UnityEngine.UI;

namespace VoxelRacer
{
    public sealed partial class VoxelRepairUpgradeSceneController
    {
        private GameObject garageRepairPanel, garageUpgradePanel, garageSettingsPanel, garageHome;
        private GameObject garageSettingsOverlay;
        private Text garageWaveDebugLabel;
        private bool GarageSettingsVisible => garageSettingsOverlay != null && garageSettingsOverlay.activeSelf;
        private RectTransform garageCashFrame, garageSettingsButton;
        private VoxelMissionBriefing garageLevelPreview;
        private GameObject garagePreviewHud;
        private bool garageLevelPreviewOpen, garagePreviewHudWasActive, garagePreviewCanvasWasActive;
        private static readonly Color RepairAccent = new(.55f,1f,.64f);
        private static readonly Color DangerAccent = new(.95f,.15f,.19f);
        private static readonly Color UpgradeAccent = new(.10f,.60f,1f);
        private static readonly Color LevelPreviewAccent = new(.76f,.87f,1f);
        private static readonly Color GoldAccent = new(1f,.73f,.20f);
        private static Font GarageMono => Resources.Load<Font>("Fonts/VCR_OSD_MONO_1.001") ?? VoxelHudStyles.HudFont;
        private static Font GarageHeading => Resources.Load<Font>("Fonts/Square") ?? VoxelHudStyles.HudFont;

        private static void Place(RectTransform rect, Vector2 anchor, Vector2 pos, Vector2 size)
        { rect.anchorMin=rect.anchorMax=anchor;rect.anchoredPosition=pos;rect.sizeDelta=size; }
        private static void Frame(GameObject go, Color accent, Color fill)
        {
            var image=go.GetComponent<Image>(); if(image!=null) image.enabled=false;
            var surface=new GameObject("Bevel Frame",typeof(RectTransform),typeof(VoxelGaragePanel));surface.transform.SetParent(go.transform,false);surface.transform.SetAsFirstSibling();
            var sr=(RectTransform)surface.transform;sr.anchorMin=Vector2.zero;sr.anchorMax=Vector2.one;sr.offsetMin=sr.offsetMax=Vector2.zero;
            var frame=surface.GetComponent<VoxelGaragePanel>();frame.color=fill;frame.edgeColor=accent;
            var button=go.GetComponent<Button>();
            if(button!=null){button.targetGraphic=frame;var colors=button.colors;colors.highlightedColor=new Color(1.3f,1.3f,1.3f);colors.selectedColor=Color.white;colors.pressedColor=new Color(.7f,.7f,.7f);button.colors=colors;}
            var glow=surface.AddComponent<Outline>();glow.effectColor=new Color(accent.r,accent.g,accent.b,.22f);glow.effectDistance=new Vector2(3,3);
        }
        private static Text Caption(Transform parent,string name,string value,int size,Vector2 anchor,Vector2 pos,Vector2 bounds)
        {
            var t=VoxelMenuUi.CreateText(parent,name,value,size,TextAnchor.MiddleCenter,anchor,pos,bounds);
            t.font=GarageMono;t.color=new Color(.55f,.61f,.67f);return t;
        }
        private void ShowGaragePanel(GameObject selected)
        {
            HideGarageSettings();
            CancelUpgradePlacement();
            if (garageRepairPanel.activeSelf != (selected == garageRepairPanel) ||
                garageUpgradePanel.activeSelf != (selected == garageUpgradePanel))
                BeginGarageCameraTransition();
            garageRepairPanel.SetActive(selected==garageRepairPanel);
            garageUpgradePanel.SetActive(selected==garageUpgradePanel);
            garageHome.SetActive(selected==null);
            if (garageDockShade != null) garageDockShade.SetActive(selected==garageUpgradePanel);
            LayoutGarageDock();
            LayoutGarageFeedback();
            ApplyGaragePreviewViewport();
        }
        private void ShowGarageSettings()
        {
            placementPointerHeld = rotatingCar = pinching = false;
            garageWaveDebugLabel.text = VoxelFpsCounter.ShowWaveDebug ? "WAVE DEBUG ON" : "WAVE DEBUG OFF";
            garageSettingsOverlay.transform.SetAsLastSibling();
            garageSettingsOverlay.SetActive(true);
        }
        private void HideGarageSettings()
        {
            if (garageSettingsOverlay != null) garageSettingsOverlay.SetActive(false);
        }
        private void ShowGarageLevelPreview()
        {
            if (!isActiveAndEnabled || isLoading || VoxelLoadingScreen.IsLoading || VoxelMissionBriefing.IsShowing ||
                GarageSettingsVisible || MissionStartWarningVisible || !garageHome.activeSelf) return;
            placementPointerHeld = rotatingCar = pinching = false;
            garageLevelPreviewOpen = true;
            garagePreviewCanvasWasActive = garageCanvas.gameObject.activeSelf;
            garagePreviewHud = transform.Find("Player Integrity HUD")?.gameObject;
            garagePreviewHudWasActive = garagePreviewHud != null && garagePreviewHud.activeSelf;
            garageCanvas.gameObject.SetActive(false);
            if (garagePreviewHud != null) garagePreviewHud.SetActive(false);
            garageLevelPreview = VoxelMissionBriefing.Present(transform, VoxelTrackProgressState.NextTrack, null,
                CloseGarageLevelPreview, alongsideRace: true, previewOnly: true);
        }
        private void CloseGarageLevelPreview()
        {
            if (!garageLevelPreviewOpen) return;
            garageLevelPreviewOpen = false;
            garageLevelPreview?.Close();
            if (garageCanvas != null) garageCanvas.gameObject.SetActive(garagePreviewCanvasWasActive);
            if (garagePreviewHud != null) garagePreviewHud.SetActive(garagePreviewHudWasActive);
        }
        private void ResetGarageRun()
        {
            if (isLoading || !GarageSettingsVisible) return;
            CancelUpgradePlacement();
            VoxelCarRunState.ResetAndReturnToMainMenu();
        }
        private void StyleGarageUi(RectTransform canvas)
        {
            var scaler=canvas.GetComponent<CanvasScaler>();scaler.matchWidthOrHeight=1;scaler.enabled=false;scaler.enabled=true;
            var shade=new GameObject("Header Shade",typeof(RectTransform),typeof(CanvasRenderer),typeof(VoxelGarageHeaderShade));shade.transform.SetParent(canvas,false);shade.transform.SetAsFirstSibling();Place((RectTransform)shade.transform,new(.5f,1),new(0,-200),new(3000,400));shade.GetComponent<VoxelGarageHeaderShade>().raycastTarget=false;
            var title=canvas.Find("Workshop Title").GetComponent<Text>();title.text="GARAGE";title.font=GarageHeading;title.fontSize=82;title.color=Color.white;
            Place(title.rectTransform,new Vector2(.5f,1),new Vector2(0,-85),new Vector2(620,100));
            Caption(canvas,"Garage Subtitle","REPAIR  ·  UPGRADE",22,new(.5f,1),new(0,-146),new(720,35));
            for(int side=-1;side<=1;side+=2) for(int i=0;i<2;i++)
            { var line=VoxelMenuUi.CreatePanel(canvas,"Header Wing",new(.5f,1),new(side*285,-74-i*20),new(135-i*25,11));line.color=new Color(.34f,.39f,.45f);line.raycastTarget=false; }
            var cash=VoxelMenuUi.CreatePanel(canvas,"Cash Frame",new(1,1),new(-198.5f,-80),new(325,80));
            garageCashFrame = cash.rectTransform;
            Frame(cash.gameObject,new Color(.32f,.38f,.45f),new Color(.018f,.029f,.044f,.94f));
            currencyText.transform.SetParent(cash.transform,false);Place(currencyText.rectTransform,new(.5f,.5f),new(22,0),new(260,65));
            currencyText.font=GarageMono;currencyText.fontSize=40;currencyText.alignment=TextAnchor.MiddleCenter;currencyText.color=Color.white;
            currencyText.resizeTextForBestFit=true;currencyText.resizeTextMinSize=22;currencyText.resizeTextMaxSize=40;
            for(int i=0;i<3;i++)
            {var note=VoxelMenuUi.CreatePanel(cash.transform,"Cash Stack",new(.5f,.5f),new(-127,-12+i*10),new(38,16));note.color=new Color(.16f,.62f+i*.14f,.16f);note.transform.localRotation=Quaternion.Euler(0,0,-15);note.raycastTarget=false;
             var band=VoxelMenuUi.CreatePanel(note.transform,"Cash Band",new(.5f,.5f),Vector2.zero,new(7,16));band.color=new Color(.05f,.30f,.08f);band.raycastTarget=false;}
            garageHome=new GameObject("Garage Home",typeof(RectTransform));garageHome.transform.SetParent(canvas,false);
            var hr=(RectTransform)garageHome.transform;hr.anchorMin=Vector2.zero;hr.anchorMax=Vector2.one;hr.offsetMin=hr.offsetMax=Vector2.zero;
            garageRepairPanel=canvas.Find("Repair Panel").gameObject;
            garageUpgradePanel=canvas.Find("Car Upgrade Panel").gameObject;
            Place((RectTransform)garageRepairPanel.transform,new(0,1),new(395,-695),new(680,700));
            Frame(garageRepairPanel,RepairAccent,new Color(.025f,.085f,.045f,.97f));
            var repairLabels=new[]{repair10ButtonLabel,repair25ButtonLabel,repair50ButtonLabel,fullRepairButtonLabel};
            for(int i=0;i<repairLabels.Length;i++)
            {var button=repairLabels[i].GetComponentInParent<Button>();button.transform.SetParent(garageRepairPanel.transform,false);
             Place((RectTransform)button.transform,new(.5f,.5f),new(0,190-i*115),new(610,100));
             Place(repairLabels[i].rectTransform,new(.5f,.5f),Vector2.zero,new(580,95));repairLabels[i].font=GarageMono;repairLabels[i].fontSize=36;
             Frame(button.gameObject,RepairAccent,new Color(.09f,.26f,.14f,.95f));}
            VoxelMenuUi.CreateText(garageRepairPanel.transform,"Repair Heading","REPAIR",54,TextAnchor.MiddleCenter,new(.5f,.5f),new(0,292),new(380,70)).color=RepairAccent;
            var settingsOverlay=VoxelMenuUi.CreatePanel(canvas,"Garage Settings Overlay",new(.5f,.5f),Vector2.zero,Vector2.zero);
            settingsOverlay.rectTransform.anchorMin=Vector2.zero;settingsOverlay.rectTransform.anchorMax=Vector2.one;
            settingsOverlay.rectTransform.offsetMin=settingsOverlay.rectTransform.offsetMax=Vector2.zero;
            settingsOverlay.color=new Color(0,0,0,.65f);settingsOverlay.raycastTarget=true;
            garageSettingsOverlay=settingsOverlay.gameObject;
            garageSettingsPanel=VoxelMenuUi.CreatePanel(settingsOverlay.transform,"Garage Settings",new(.5f,.5f),Vector2.zero,new(580,540)).gameObject;
            Frame(garageSettingsPanel,new Color(.4f,.48f,.56f),new Color(.02f,.03f,.045f,.98f));
            VoxelMenuUi.CreateText(garageSettingsPanel.transform,"Settings Title","SETTINGS",55,TextAnchor.MiddleCenter,new(.5f,.5f),new(0,205),new(420,80));
            VoxelAudioVolumeSlider.Create(garageSettingsPanel.transform, 105f, 460f, UpgradeAccent);
            var waveDebug=VoxelMenuUi.CreateButton(garageSettingsPanel.transform,"Wave Debug Toggle","",35,new(.5f,.5f),new(0,10),new(460,70),()=>{});
            garageWaveDebugLabel=waveDebug.GetComponentInChildren<Text>();
            garageWaveDebugLabel.text=VoxelFpsCounter.ShowWaveDebug?"WAVE DEBUG ON":"WAVE DEBUG OFF";
            waveDebug.onClick.AddListener(()=>
            {
                VoxelFpsCounter.SetWaveDebugVisible(!VoxelFpsCounter.ShowWaveDebug);
                garageWaveDebugLabel.text=VoxelFpsCounter.ShowWaveDebug?"WAVE DEBUG ON":"WAVE DEBUG OFF";
            });
            var reset=VoxelMenuUi.CreateButton(garageSettingsPanel.transform,"Reset Run Button","RESET RUN",35,
                new(.5f,.5f),new(0,-95),new(460,70),ResetGarageRun);
            Frame(reset.gameObject,DangerAccent,new Color(.17f,.025f,.035f,.95f));
            Caption(garageSettingsPanel.transform,"Reset Run Description","CLEARS CASH, UPGRADES AND PROGRESS\nRETURNS TO MAIN MENU",20,
                new(.5f,.5f),new(0,-165),new(510,56));
            foreach(var panel in new[]{garageRepairPanel,garageUpgradePanel,garageSettingsPanel})
            {
                bool isUpgradePanel = panel == garageUpgradePanel;
                bool isRepairPanel = panel == garageRepairPanel;
                var close=VoxelMenuUi.CreateButton(panel.transform,"Close Panel",isUpgradePanel || isRepairPanel ? "BACK" : "X",30,
                    isUpgradePanel ? new Vector2(0,1) : isRepairPanel ? new Vector2(.5f,.5f) : new Vector2(1,1),
                    isUpgradePanel ? new Vector2(112,-55) : isRepairPanel ? new Vector2(0,-272) : new Vector2(-34,-33),
                    isUpgradePanel || isRepairPanel ? new Vector2(200,90) : new Vector2(45,42),
                    ()=>{if(panel==garageSettingsPanel) HideGarageSettings();else ShowGaragePanel(null);});
                Frame(close.gameObject,new Color(.4f,.45f,.5f),new Color(.02f,.03f,.04f));
                close.GetComponentInChildren<Text>().font = GarageMono;
            }
            HomeButton("Repair Menu Button","REPAIR","RESTORE YOUR VEHICLE",-530,RepairAccent,()=>ShowGaragePanel(garageRepairPanel),false);
            HomeButton("Upgrade Menu Button","UPGRADES","MAKE IT STRONGER",-735,UpgradeAccent,()=>ShowGaragePanel(garageUpgradePanel),true);
            HomeButton("Level Preview Button","LEVEL PREVIEW","SEE THE NEXT MISSION",-940,LevelPreviewAccent,ShowGarageLevelPreview,true,true);
            var settings=VoxelMenuUi.CreateButton(canvas,"Settings Button","",40,new(1,1),new(-419,-80),new(80,80),ShowGarageSettings);
            garageSettingsButton = (RectTransform)settings.transform;
            Frame(settings.gameObject,new Color(.36f,.43f,.5f),new Color(.025f,.035f,.05f,.95f));
            var cog=new GameObject("Settings Cog",typeof(RectTransform),typeof(VoxelGarageUpgradeIcon));
            cog.transform.SetParent(settings.transform,false);
            Place((RectTransform)cog.transform,new(.5f,.5f),Vector2.zero,new(46,46));
            var cogGraphic=cog.GetComponent<VoxelGarageUpgradeIcon>();
            cogGraphic.kind=VoxelGarageIconKind.Settings;cogGraphic.color=Color.white;cogGraphic.raycastTarget=false;
            StyleNextMission();
            Place(feedbackText.rectTransform,new(.5f,1),new(0,-210),new(850,36));feedbackText.fontSize=24;feedbackText.color=Color.white;
            feedbackText.font=GarageMono;
            feedbackText.resizeTextForBestFit=true;feedbackText.resizeTextMinSize=14;feedbackText.resizeTextMaxSize=24;
            garageCanvas = canvas;
            if (workshopCamera != null) garageCameraOriginalRect = workshopCamera.rect;
            ShowGaragePanel(null);
        }

        private void LayoutGarageHeader(Vector2 size, Rect safe)
        {
            if (garageCashFrame == null || garageSettingsButton == null) return;
            float sx = size.x / Mathf.Max(1, Screen.width), sy = size.y / Mathf.Max(1, Screen.height);
            float right = Mathf.Max(36, (Screen.width - safe.xMax) * sx + 18);
            float top = Mathf.Max(40, (Screen.height - safe.yMax) * sy + 18);
            Place(garageCashFrame, new Vector2(1, 1), new Vector2(-right - 162.5f, -top - 40), new Vector2(325, 80));
            Place(garageSettingsButton, new Vector2(1, 1), new Vector2(-right - 325 - 18 - 40, -top - 40), new Vector2(80, 80));
            LayoutGarageRepairPanel(size, safe);
        }

        private void LayoutGarageRepairPanel(Vector2 size, Rect safe)
        {
            if (garageRepairPanel == null) return;
            float sx = size.x / Mathf.Max(1, Screen.width), sy = size.y / Mathf.Max(1, Screen.height);
            float left = Mathf.Max(55, safe.xMin * sx + 20);
            float bottom = Mathf.Max(24, safe.yMin * sy + 20);
            float top = 345; // Below the dial, including its damage pulse and a visible gap.
            var dial = transform.Find("Player Integrity HUD/Integrity Dial Backplate") as RectTransform;
            if (dial != null)
            {
                var bounds = RectTransformUtility.CalculateRelativeRectTransformBounds(garageCanvas, dial);
                top = Mathf.Max(top, size.y * .5f - bounds.min.y + 28);
            }
            float right = Mathf.Max(20, (Screen.width - safe.xMax) * sx + 20);
            float scale = Mathf.Clamp01(Mathf.Min((size.y - top - bottom) / 700, (size.x - left - right) / 680));
            var panel = (RectTransform)garageRepairPanel.transform;
            panel.localScale = Vector3.one * scale;
            Place(panel, new Vector2(0, 1), new Vector2(left + 340 * scale, -top - 350 * scale), new Vector2(680, 700));
        }
        private void HomeButton(string name,string title,string subtitle,float y,Color accent,UnityEngine.Events.UnityAction action,bool bars,bool preview=false)
        {
            var button=VoxelMenuUi.CreateButton(garageHome.transform,name,title,62,new(0,1),new(390,y),new(650,165),action);
            Frame(button.gameObject,accent,preview?new Color(.10f,.16f,.23f,.96f):bars?new Color(.015f,.06f,.105f,.96f):new Color(.075f,.24f,.125f,.96f));
            var label=button.GetComponentInChildren<Text>();label.font=GarageHeading;label.fontSize=52;label.alignment=TextAnchor.MiddleLeft;Place(label.rectTransform,new(.5f,.5f),new(45,23),new(380,78));
            label.resizeTextForBestFit=true;label.resizeTextMinSize=30;label.resizeTextMaxSize=52;
            Caption(button.transform,"Action Subtitle",subtitle,24,new(.5f,.5f),new(45,-35),new(400,40));
            Caption(button.transform,"Chevrons",">>",53,new(.5f,.5f),new(265,0),new(90,75)).color=Color.white;
            if(bars)for(int i=0;i<3;i++)
            {var icon=VoxelMenuUi.CreatePanel(button.transform,"Action Icon",new(.5f,.5f),new Vector2(-252+i*28,-20+i*15),new Vector2(21,35+i*30));icon.color=Color.white;icon.raycastTarget=false;}
            else
            {
                var tool=new GameObject("Wrench Icon",typeof(RectTransform));tool.transform.SetParent(button.transform,false);
                Place((RectTransform)tool.transform,new(.5f,.5f),new(-225,0),new(100,100));tool.transform.localRotation=Quaternion.Euler(0,0,-42);
                Vector2[] positions={new(0,-25),new(-20,25),new(20,25),new(0,9)};
                Vector2[] sizes={new(18,70),new(16,35),new(16,35),new(50,18)};
                for(int i=0;i<4;i++){var bit=VoxelMenuUi.CreatePanel(tool.transform,"Wrench",new(.5f,.5f),positions[i],sizes[i]);bit.color=Color.white;bit.raycastTarget=false;}
            }
        }
    }
}
