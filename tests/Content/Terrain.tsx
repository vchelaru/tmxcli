<?xml version="1.0" encoding="UTF-8"?>
<tileset version="1.9" tiledversion="1.9.0" name="Terrain" tilewidth="16" tileheight="16" tilecount="256" columns="16">
 <image source="Terrain.png" width="256" height="256"/>
 <tile id="1" probability="0.1"/>
 <tile id="2" class="Grass" probability="0.25"/>
 <tile id="5" class="Rock">
  <properties>
   <property name="Hardness" type="float" value="2.5"/>
  </properties>
 </tile>
 <tile id="32">
  <animation>
   <frame tileid="32" duration="100"/>
   <frame tileid="33" duration="150"/>
   <frame tileid="34" duration="100"/>
  </animation>
 </tile>
 <wangsets>
  <wangset name="Edges" type="corner" tile="-1">
   <wangcolor name="Grass" color="#00ff00" tile="-1" probability="1"/>
   <wangtile tileid="1" wangid="0,1,0,1,0,1,0,1"/>
   <wangtile tileid="2" wangid="0,1,0,0,0,1,0,1"/>
  </wangset>
 </wangsets>
</tileset>
