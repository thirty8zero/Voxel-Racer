using System;
using System.Collections.Generic;
using System.Reflection;
using Sirenix.OdinInspector;
using Sirenix.OdinInspector.Editor;
using UnityEditor;
using UnityEngine;

namespace VoxelRacer.Editor
{
    [CustomEditor(typeof(VoxelLandscapeProfile)), CanEditMultipleObjects]
    internal sealed class VoxelLandscapeProfileEditor : OdinEditor
    {
        public override void OnInspectorGUI()
        {
            EditorGUILayout.HelpBox("Route distances are measured along the road. Variable Route uses seeded coastal lengths/spacing and independent right-side jungle, rock and occasional waterfalls. Restart the race after layout or vegetation changes so every cached layer regenerates together. The driving road remains level.", MessageType.Info);
            base.OnInspectorGUI();
        }
    }
    public sealed class VoxelLandscapeProfileLayout : OdinAttributeProcessor<VoxelLandscapeProfile>
    {
        public override void ProcessChildMemberAttributes(InspectorProperty parent, MemberInfo member, List<Attribute> attributes)
        {
            if (!(member is FieldInfo)) return;
            attributes.RemoveAll(a => a is HeaderAttribute);
            attributes.Add(new FoldoutGroupAttribute(VoxelTrackOdinLayout.Section(typeof(VoxelLandscapeProfile),member.Name)));
            if(member.Name=="rightSectionLength")attributes.Add(new LabelTextAttribute("Rock Section Spacing (m)"));
            if(member.Name=="coastLengthRange")attributes.Add(new LabelTextAttribute("Coast Length Min / Max (m)"));
            if(member.Name=="cliffLengthRange")attributes.Add(new LabelTextAttribute("Rock Length Min / Max (m)"));
            if(member.Name=="featureFringeWidth"||member.Name=="undergrowthPatchSize"||member.Name=="undergrowthPatchStrength")
                attributes.Add(new ShowIfAttribute("integratedScenery"));
            if(member.Name=="repeatDistance"||member.Name=="coastStart"||member.Name=="coastEnd"||member.Name=="landmarkDistance")
                attributes.Add(new HideIfAttribute("variableRoute"));
            if(member.Name=="coastSpacing"||member.Name=="coastLengthRange"||member.Name=="cliff"||member.Name.StartsWith("cliff")||
                member.Name=="rightSectionLength"||member.Name.StartsWith("waterfall")||member.Name=="minimumWaterfallSeparation"||member.Name=="featureQuietGap")
                attributes.Add(new ShowIfAttribute("variableRoute"));
        }
    }
    [CustomEditor(typeof(VoxelForestPalette)),CanEditMultipleObjects]
    internal sealed class VoxelForestPaletteEditor : OdinEditor { }
}
