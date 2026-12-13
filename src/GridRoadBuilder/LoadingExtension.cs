using System;
using GridRoadBuilder.Tool;
using ICities;
using UnityEngine;

namespace GridRoadBuilder
{
    /// <summary>
    /// Attaches and cleans up the GridRoadTool when entering or leaving a city or map editor.
    /// </summary>
    public sealed class GridRoadLoadingExtension : LoadingExtensionBase
    {
        public override void OnLevelLoaded(LoadMode mode)
        {
            base.OnLevelLoaded(mode);

            if (mode != LoadMode.LoadGame &&
                mode != LoadMode.NewGame &&
                mode != LoadMode.NewGameFromScenario &&
                mode != LoadMode.NewMap &&
                mode != LoadMode.LoadMap)
            {
                return;
            }

            try
            {
                GridRoadTool.Create();
            }
            catch (Exception ex)
            {
                Debug.LogException(ex);
            }
        }

        public override void OnLevelUnloading()
        {
            try
            {
                GridRoadTool.DestroyInstance();
            }
            catch (Exception ex)
            {
                Debug.LogException(ex);
            }

            base.OnLevelUnloading();
        }
    }
}
