using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace YutArena.UI
{
    public sealed class ControlsDeviceTabs : MonoBehaviour
    {
        [SerializeField] private Button keyboardTab, controllerTab;
        [SerializeField] private Texture2D selectedTexture, normalTexture;
        [SerializeField] private GameObject[] keyboardCells, controllerCells;
        private Button defaultsButton;
        public bool IsController { get; private set; }

        public void Bind(Button defaults, Action cancelBinding, Color selectedColor, Color normalColor)
        {
            defaultsButton = defaults;
            void Select(bool controller)
            {
                if (controller && !IsController) cancelBinding();
                IsController = controller;
                foreach (var cell in keyboardCells) cell.SetActive(!controller);
                foreach (var cell in controllerCells) cell.SetActive(controller);
                defaults.interactable = !controller;
                Paint(keyboardTab, !controller);
                Paint(controllerTab, controller);
            }
            void Paint(Button button, bool selected)
            {
                ((RawImage)button.targetGraphic).texture = selected ? selectedTexture : normalTexture;
                button.GetComponentInChildren<TMP_Text>().color = selected ? selectedColor : normalColor;
            }
            SettingsPanelView.Click(keyboardTab, () => Select(false));
            SettingsPanelView.Click(controllerTab, () => Select(true));
            Select(false);
        }

        private void OnDisable()
        {
            if (defaultsButton) defaultsButton.interactable = true;
        }
    }
}
