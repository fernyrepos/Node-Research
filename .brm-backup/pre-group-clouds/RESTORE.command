#!/bin/bash
set -e
cd "$(dirname "$0")/../.."
cp .brm-backup/pre-group-clouds/MainTabWindow_BetterResearch.cs 1.6/Source/UI/
cp .brm-backup/pre-group-clouds/BetterResearchMenuSettings.cs 1.6/Source/
cp .brm-backup/pre-group-clouds/BetterResearchMenuMod.cs 1.6/Source/
cp .brm-backup/pre-group-clouds/Keys.xml Languages/English/Keyed/
cp .brm-backup/pre-group-clouds/BetterResearchMenu.dll 1.6/Assemblies/
rm -f 1.6/Source/UI/GroupClouds.cs 1.6/Defs/ResearchClusterDefs.xml
echo "Group clouds removed. Mod restored to pre-clouds state."
