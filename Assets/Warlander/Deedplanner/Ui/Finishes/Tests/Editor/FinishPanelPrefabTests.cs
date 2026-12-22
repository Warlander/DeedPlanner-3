using System.Linq;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Warlander.Deedplanner.Editing;

namespace Warlander.Deedplanner.Ui.Finishes.Tests
{
    public class FinishPanelPrefabTests
    {
        [TestCase("Walls", "Wooden left arched wall", "Wooden right arched wall")]
        [TestCase("Objects", "Armchair", "Pauper's high chair")]
        public void SelectionNameKeepsItsBaselineWhenLettersExtendBelowIt(string tab, string first, string second)
        {
            var root = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Prefabs/MainScene/Tabs/{tab} Tab.prefab");
            var canvas = new GameObject("Selection", typeof(RectTransform), typeof(Canvas));
            try
            {
                canvas.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
                var name = Object.Instantiate(root.GetComponentInChildren<FinishNameView>(true), canvas.transform, false);
                var label = name.GetComponent<TMP_Text>();
                label.rectTransform.sizeDelta = new Vector2(319, name.GetComponent<LayoutElement>().preferredHeight);

                float Baseline(string text)
                {
                    name.SetText(text);
                    label.ForceMeshUpdate();
                    Assert.That(label.isTextTruncated, Is.False);
                    Assert.That(label.textInfo.lineCount, Is.EqualTo(1));
                    return label.textInfo.characterInfo[0].baseLine;
                }

                Assert.That(Baseline(second), Is.EqualTo(Baseline(first)).Within(0.01f));
            }
            finally
            {
                Object.DestroyImmediate(canvas);
            }
        }

        [TestCase("Objects")]
        [TestCase("Walls")]
        public void TreeFadesIntoDividerAndLeavesRoomBelowDyeButtons(string tab)
        {
            var root = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Prefabs/MainScene/Tabs/{tab} Tab.prefab");
            var panel = root.GetComponentInChildren<FinishPanelView>(true);
            var tree = (RectTransform)new SerializedObject(panel).FindProperty("_tree").objectReferenceValue;
            var fade = (RectTransform)tree.Find("Catalog Fade");
            var lower = fade.Find("Catalog Bottom Fade").GetComponent<RawImage>();
            var divider = (RectTransform)panel.transform.Find("Finish Divider");
            var layout = root.GetComponent<VerticalLayoutGroup>();
            RectOffset padding = panel.GetComponent<VerticalLayoutGroup>().padding;

            Assert.That(lower.texture, Is.EqualTo(fade.GetComponent<Image>().sprite.texture));
            Assert.That(lower.uvRect.height, Is.Negative);
            Assert.That(lower.raycastTarget, Is.False);
            Assert.That(fade.offsetMin.y + layout.spacing, Is.EqualTo(divider.anchoredPosition.y).Within(0.01f));
            var scroll = tree.Find("Tree Root").GetComponent<ScrollRect>();
            Assert.That(scroll.GetComponent<RectMask2D>().softness.y, Is.Positive);
            Assert.That(scroll.content.GetComponent<VerticalLayoutGroup>().padding.bottom, Is.Positive);
            const int belowScreen = 5;
            Assert.That(layout.padding.bottom + padding.bottom - belowScreen, Is.GreaterThanOrEqualTo(padding.left));
        }

        [TestCase("Walls", 90)]
        [TestCase("Objects", 135)]
        public void TabOwnsFixedPanelBelowTree(string tab, int height)
        {
            var root = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Prefabs/MainScene/Tabs/{tab} Tab.prefab");
            var panel = root.GetComponentsInChildren<FinishPanelView>(true).Single();
            var view = new SerializedObject(panel);
            var tree = (RectTransform)view.FindProperty("_tree").objectReferenceValue;
            Assert.That(panel.transform.parent, Is.EqualTo(tree.parent));
            Assert.That(panel.transform.GetSiblingIndex(), Is.GreaterThan(tree.GetSiblingIndex()));
            var size = panel.GetComponent<LayoutElement>();
            Assert.That(size.minHeight, Is.EqualTo(height));
            Assert.That(size.preferredHeight, Is.EqualTo(height));
            Assert.That(size.flexibleHeight, Is.Zero);

            bool objects = tab == "Objects";
            Component updater = objects
                ? (Component)root.GetComponent<DecorationUpdaterView>()
                : root.GetComponent<WallUpdaterView>();
            var owner = new SerializedObject(updater);
            Assert.That(owner.FindProperty("_finishPanel").objectReferenceValue, Is.EqualTo(panel));
            Assert.That(view.FindProperty("_material").objectReferenceValue != null, Is.EqualTo(objects));
            if (objects)
            {
                var controls = owner.FindProperty("_placementControls");
                Assert.That(Enumerable.Range(0, controls.arraySize).Count(index =>
                    controls.GetArrayElementAtIndex(index).objectReferenceValue == panel.gameObject), Is.EqualTo(1));
                var material = (TMP_Dropdown)view.FindProperty("_material").objectReferenceValue;
                Assert.That(material.itemImage, Is.Not.Null);
                Assert.That(material.captionImage, Is.Not.Null);
            }

            var picker = (ScrollRect)view.FindProperty("_picker").objectReferenceValue;
            Assert.That(picker.GetComponent<LayoutElement>().ignoreLayout, Is.True);
            Assert.That(picker.content.parent, Is.EqualTo(picker.viewport));
            Assert.That(picker.gameObject.activeSelf, Is.False);
            Assert.That(view.FindProperty("_recent").arraySize, Is.EqualTo(RecentDyes.Capacity));
            foreach (string field in new[] { "_primary", "_secondary" })
            {
                foreach (string control in new[] { "_button", "_fill", "_slash", "_label" })
                {
                    Assert.That(view.FindProperty(field + "." + control).objectReferenceValue, Is.Not.Null);
                }
            }
        }
    }
}
