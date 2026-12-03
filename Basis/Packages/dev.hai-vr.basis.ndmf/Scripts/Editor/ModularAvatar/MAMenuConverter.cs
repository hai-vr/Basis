#nullable enable
using System.Collections.Generic;
using System.Linq;
using HVR.Basis.Comms;
using HVR.Vixxy;
using nadena.dev.modular_avatar.core;
using UnityEngine;

namespace HVR.Basis.NDMF.ModularAvatar
{
    /// Modular Avatar menu items -> Vixxy controls and Vixxy menu items.
    /// Parameter assignment is a port of Modular Avatar 1.19.0 ParameterAssignerPass (MIT, Copyright (c) 2022 bd_), which only runs on
    /// VRChat: on Basis there are no declared expression parameters, so its "parameter not declared" branches always apply.
    internal static class MAMenuConverter
    {
        internal const string AutomaticParameterPrefix = "__MA/AutoParam/";

        /// Modular Avatar ParameterAssignerPass.ShouldAssignParametersToMami.
        internal static bool ShouldAssignParametersToMami(ModularAvatarMenuItem item)
        {
            var control = item.PortableControl;
            switch (control.Type)
            {
                case PortableControlType.Button:
                case PortableControlType.Toggle:
                    break;
                default:
                    return false;
            }

            foreach (var rc in item.GetComponentsInChildren<ReactiveComponent>(true))
            {
                if (rc.transform == item.transform) return true;
                var parentMami = rc.GetComponentInParent<ModularAvatarMenuItem>();
                if (parentMami == item) return true;
            }

            return false;
        }

        private static bool IsToggleOrButton(ModularAvatarMenuItem item) =>
            item.PortableControl.Type == PortableControlType.Toggle || item.PortableControl.Type == PortableControlType.Button;

        /// The parameter of every Toggle / Button menu item, with the value each item selects and the default value of the parameter.
        internal static Dictionary<string, MenuParam> AssignParameters(GameObject avatarRoot, out Dictionary<ModularAvatarMenuItem, MenuParam> paramOfItem)
        {
            var byName = new Dictionary<string, MenuParam>();
            var order = new List<MenuParam>();
            paramOfItem = new Dictionary<ModularAvatarMenuItem, MenuParam>();

            foreach (var mami in avatarRoot.GetComponentsInChildren<ModularAvatarMenuItem>(true))
            {
                if (!IsToggleOrButton(mami)) continue;
                var paramName = mami.PortableControl.Parameter;
                if (string.IsNullOrWhiteSpace(paramName))
                {
                    if (!ShouldAssignParametersToMami(mami)) continue;
                    paramName = AutomaticParameterPrefix + mami.gameObject.name;
                }

                if (!byName.TryGetValue(paramName, out var param))
                {
                    param = new MenuParam { Name = paramName };
                    byName[paramName] = param;
                    order.Add(param);
                }
                param.Items.Add(mami);
                paramOfItem[mami] = param;
            }

            foreach (var param in order)
            {
                var list = param.Items;
                int? defaultValue = null;
                var floatDefault = list.FirstOrDefault(m => m.isDefault && !m.automaticValue)?.PortableControl.Value;
                if (floatDefault.HasValue) defaultValue = (int)floatDefault.Value;
                if (list.Count == 1 && list[0].isDefault && list[0].automaticValue) defaultValue = 1;

                var usedValues = new HashSet<int>();
                if (defaultValue.HasValue) usedValues.Add(defaultValue.Value);
                foreach (var item in list)
                {
                    if (!item.automaticValue) usedValues.Add((int)item.PortableControl.Value);
                }

                if (!defaultValue.HasValue)
                {
                    for (var i = 0; i < 256; i++)
                    {
                        if (!usedValues.Contains(i))
                        {
                            defaultValue = i;
                            usedValues.Add(i);
                            break;
                        }
                    }
                }

                var nextValue = 1;
                foreach (var mami in list)
                {
                    float value;
                    if (mami.automaticValue)
                    {
                        if (mami.isDefault)
                        {
                            value = defaultValue.GetValueOrDefault();
                        }
                        else
                        {
                            while (usedValues.Contains(nextValue) && nextValue < 256) nextValue++;
                            value = nextValue;
                            usedValues.Add(nextValue);
                        }
                    }
                    else
                    {
                        value = mami.PortableControl.Value;
                    }

                    param.Values[mami] = value;
                    param.Saved |= mami.isSaved;
                    param.Synced |= mami.isSynced;
                }

                param.DefaultValue = defaultValue.GetValueOrDefault();
            }

            return byName;
        }

        /// The condition of the closest menu item (Modular Avatar AssignMenuItemParameter): the parameter equals the item's value, +/- 0.005.
        internal static MenuCond? ConditionOf(ModularAvatarMenuItem mami, Dictionary<ModularAvatarMenuItem, MenuParam> paramOfItem)
        {
            if (paramOfItem.TryGetValue(mami, out var param))
            {
                var value = param.Values[mami];
                return new MenuCond { ParamName = param.Name, Param = param, Lo = value - 0.005f, Hi = value + 0.005f };
            }

            // A menu item of another type with an explicit parameter (e.g. the "open" parameter of a puppet): nothing on Basis drives it,
            // so it keeps its default value, 0.
            var control = mami.PortableControl;
            if (string.IsNullOrWhiteSpace(control.Parameter)) return null;
            return new MenuCond { ParamName = control.Parameter, Param = null, Lo = control.Value - 0.005f, Hi = control.Value + 0.005f };
        }

        internal static string TitleOf(ModularAvatarMenuItem mami) => string.IsNullOrEmpty(mami.label) ? mami.gameObject.name : mami.label;

        /// Creates the Vixxy controls and menu items for the menu. Returns the number of menu entries created.
        internal static int EmitMenu(GameObject avatarRoot, Dictionary<string, MenuParam> parameters, MAReactiveConverter.Reporter report)
        {
            var created = 0;

            // Toggles, buttons and radio groups: one control per parameter, on the first menu item of that parameter.
            foreach (var param in parameters.Values)
            {
                var host = param.Items[0];
                var values = param.ChoiceValues();
                var control = host.gameObject.AddComponent<HVRVixxyControl>();
                control.address = new HVRAddressSelector { path = param.Name };
                control.choices = values.Select(value => new HVRVixxyChoiceControl { title = ChoiceTitle(param, value), value = value }).ToArray();
                control.defaultValue = param.DefaultValue;
                control.networked = param.Synced;
                control.transition = HVRVixxyTransitionMode.None;

                var menuItem = host.gameObject.AddComponent<HVRVixxyMenuItem>();
                menuItem.control = control;
                menuItem.titleSelection = HVRVixxyTitleSelection.UseCustomTitle;
                menuItem.title = param.Items.Count == 1 ? TitleOf(host) : ParamTitle(param);
                menuItem.icon = host.PortableControl.Icon;
                menuItem.presentation = HVRVixxyControlPresentation.Default;
                menuItem.remember = param.Saved ? HVRVixxyRememberScope.RememberInThisAvatar : HVRVixxyRememberScope.DoNotRemember;
                created++;
            }

            foreach (var mami in avatarRoot.GetComponentsInChildren<ModularAvatarMenuItem>(true))
            {
                var portable = mami.PortableControl;
                switch (portable.Type)
                {
                    case PortableControlType.SubMenu:
                    {
                        // Vixxy convention: a menu item with no control is a sub-menu; its items are its children.
                        // Also for the "Menu Asset" source: a VRChat menu asset has no equivalent on Basis, but the sub-menu stays.
                        if (mami.MenuSource == SubmenuSource.Children && mami.menuSource_otherObjectChildren != null && mami.menuSource_otherObjectChildren != mami.gameObject)
                        {
                            report.Warn("submenu-other-object", $"The sub-menu \"{TitleOf(mami)}\" takes its items from another object; on Basis, a sub-menu holds its own children only.", mami);
                        }
                        if (mami.GetComponent<HVRVixxyMenuItem>() != null) break;
                        var folder = mami.gameObject.AddComponent<HVRVixxyMenuItem>();
                        folder.titleSelection = HVRVixxyTitleSelection.UseCustomTitle;
                        folder.title = TitleOf(mami);
                        folder.icon = portable.Icon;
                        created++;
                        break;
                    }
                    case PortableControlType.RadialPuppet:
                    {
                        var address = portable.SubParameters.Count > 0 ? portable.SubParameters[0] : "";
                        if (string.IsNullOrWhiteSpace(address)) break;
                        var control = mami.gameObject.AddComponent<HVRVixxyControl>();
                        control.address = new HVRAddressSelector { path = address };
                        control.choices = new[]
                        {
                            new HVRVixxyChoiceControl { title = "0%", value = 0f },
                            new HVRVixxyChoiceControl { title = "100%", value = 1f },
                        };
                        control.defaultValue = 0f;
                        control.networked = mami.isSynced;
                        control.transition = HVRVixxyTransitionMode.None;
                        var menuItem = mami.gameObject.AddComponent<HVRVixxyMenuItem>();
                        menuItem.control = control;
                        menuItem.titleSelection = HVRVixxyTitleSelection.UseCustomTitle;
                        menuItem.title = TitleOf(mami);
                        menuItem.icon = portable.Icon;
                        menuItem.presentation = HVRVixxyControlPresentation.Slider;
                        menuItem.remember = mami.isSaved ? HVRVixxyRememberScope.RememberInThisAvatar : HVRVixxyRememberScope.DoNotRemember;
                        created++;
                        break;
                    }
                    case PortableControlType.TwoAxisPuppet:
                    case PortableControlType.FourAxisPuppet:
                        report.Warn("axis-puppet", $"The menu item \"{TitleOf(mami)}\" is a {portable.Type}, which Basis does not support: it was left out of the menu.", mami);
                        break;
                }
            }

            return created;
        }

        private static string ParamTitle(MenuParam param)
        {
            if (param.Name.StartsWith(AutomaticParameterPrefix)) return param.Name.Substring(AutomaticParameterPrefix.Length);

            // Items that all sit in the same sub-menu: the sub-menu's title.
            var parents = param.Items.Select(item => item.transform.parent).Distinct().ToList();
            if (parents.Count == 1 && parents[0] != null)
            {
                var parentMami = parents[0].GetComponent<ModularAvatarMenuItem>();
                if (parentMami != null && parentMami.PortableControl.Type == PortableControlType.SubMenu) return TitleOf(parentMami);
            }

            return param.Name;
        }

        private static string ChoiceTitle(MenuParam param, float value)
        {
            foreach (var item in param.Items)
            {
                if (Mathf.Approximately(param.Values[item], value)) return TitleOf(item);
            }
            return "OFF";
        }
    }
}
