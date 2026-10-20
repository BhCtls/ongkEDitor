————————已完成————————

1.Ongeki是一个24k游戏而不是16k游戏，所以逻辑有点不同
而且，这游戏左右各扩充6范围的话实际上要准备的轨道是24k + 6k + 6k = 36k。
2.6k段落其实按36k分的话应该是
界外 界外 墙 红 绿 蓝 空 红 绿 蓝 墙 界外 界外，这样6k段就是8、16、24宽（8n）
5k段则是 墙 红 绿 紫 绿 蓝 墙，是6、12、18、24宽（6n）
4k段是 墙 红 绿 空 绿 蓝 墙，是6n
3k段不变

bell/flick
手持过滤
三分割线
镜像相关
复制物件：必须保证同一条轨道还在；
镜像物件：红色轨道上的物件和蓝色轨道上的物件交换，红绿蓝镜像变成蓝绿红在graphic原理上就行不通，且无意义；
复制轨道：必须保证同一条轨道还在；镜像轨道：仅轨道的几何位置发生变化，也就是现有的镜像逻辑
Bell视觉位置左偏0.5格

————————待办————————

1.视觉优化&视觉超优化（postpone）
4.chunithm有关的code deletion，含airAction，Crush，AirSlide，Air
5.plugins：slide合并的修改、Slide分割的修改，部分组件的删除
6.谱面Line化/Line是只有左边缘的slide/Line合并/为导出做准备/个别Line的贝塞尔

9.子弹加入，目前不知道子弹模板是什么，也不知道激光是怎么写，参考OngekiFumenEditor好了
10.导出ogkr参考https://github.com/NyagekiFumenProject/OngekiFumenEditor
导出ogkr时，XGrid-24到24对应ched0-23，尤其是ched至少要有一格宽度，而ongeki都是0宽度走xgrid的换算
*以下是可能用得到的数据
对，前面我把“lane 极值”说成边界是不严谨的。按 ongeki.md 的口径，墙壁要看 WLS/WLN/WLE 和 WRS/WRN/WRE，不是看 LLS/LCS/LRS 的最小最大。
0563 主 4key
取稳定主段 60:0 - 68:0：
- 左墙：x = -24
- 右墙：x = 24
- 墙宽：48
- 四个轨道：-16, -8, 8, 16
- 颜色顺序：红 -16，绿 -8，绿 8，蓝 16
对应原行： [0563_03.ogkr (line 610)](C:/Users/Aoi/Desktop/ogkr/music0563/0563_03.ogkr:610)、[轨道起点 (line 2043)](C:/Users/Aoi/Desktop/ogkr/music0563/0563_03.ogkr:2043)
对应ched
```json
{
  "$id": "1",
  "ApiVersion": 1,
  "TicksPerBeat": 480,
  "Selection": {
    "$id": "2",
    "StartTick": 960,
    "Duration": 1680,
    "StartLaneIndex": 0,
    "SelectedLanesCount": 24
  },
  "Revision": "a76fb1717811ed3ea8a87a957b682aa524fb6a0114c6b6553a304ca2c0deee77",
  "Notes": {
    "$id": "3",
    "taps": [],
    "exTaps": [],
    "holds": [
      {
        "$id": "4",
        "laneIndex": 0,
        "width": 24,
        "duration": 1680,
        "variant": 4,
        "startNote": {
          "$id": "5"
        },
        "endNote": {
          "$id": "6"
        },
        "startTick": 960,
        "isExStart": false
      }
    ],
    "slides": [],
    "flicks": [],
    "damages": [],
    "airs": [],
    "airActions": [],
    "crushes": [],
    "airSlides": [],
    "slas": [],
    "lines": [],
    "lineChips": [
      {
        "$id": "7",
        "tickOffset": 240,
        "host": {
          "$ref": "4"
        },
        "color": 2,
        "ordinal": 0
      },
      {
        "$id": "8",
        "tickOffset": 480,
        "host": {
          "$ref": "4"
        },
        "color": 3,
        "ordinal": 0
      },
      {
        "$id": "9",
        "tickOffset": 720,
        "host": {
          "$ref": "4"
        },
        "color": 3,
        "ordinal": 1
      },
      {
        "$id": "10",
        "tickOffset": 960,
        "host": {
          "$ref": "4"
        },
        "color": 4,
        "ordinal": 0
      },
      {
        "$id": "11",
        "tickOffset": 960,
        "host": {
          "$ref": "4"
        },
        "color": 2,
        "ordinal": 0
      },
      {
        "$id": "12",
        "tickOffset": 1200,
        "host": {
          "$ref": "4"
        },
        "color": 3,
        "ordinal": 1
      },
      {
        "$id": "13",
        "tickOffset": 1440,
        "host": {
          "$ref": "4"
        },
        "color": 3,
        "ordinal": 0
      },
      {
        "$id": "14",
        "tickOffset": 1680,
        "host": {
          "$ref": "4"
        },
        "color": 2,
        "ordinal": 0
      }
    ],
    "lineLongs": []
  }
}
```
标准 6key
这里应是“六个轨道”。用 0562 的标准 6k 段 96:1200 - 100:960：
- 左墙：x = -24
- 右墙：x = 24
- 墙宽：48
- 六个轨道：-18, -12, -6, 6, 12, 18
- 颜色顺序：红 -18，绿 -12，蓝 -6，红 6，绿 12，蓝 18
对应ched
```json
{
  "$id": "1",
  "ApiVersion": 1,
  "TicksPerBeat": 480,
  "Selection": {
    "$id": "2",
    "StartTick": 6000,
    "Duration": -2640,
    "StartLaneIndex": 0,
    "SelectedLanesCount": 24
  },
  "Revision": "f5d77335488391a7b2d565b8f00ae8e1900e11be0bf2b439ab51a28484e6be5e",
  "Notes": {
    "$id": "3",
    "taps": [],
    "exTaps": [],
    "holds": [
      {
        "$id": "4",
        "laneIndex": 0,
        "width": 24,
        "duration": 2400,
        "variant": 6,
        "startNote": {
          "$id": "5"
        },
        "endNote": {
          "$id": "6"
        },
        "startTick": 3360,
        "isExStart": false
      }
    ],
    "slides": [],
    "flicks": [],
    "damages": [],
    "airs": [],
    "airActions": [],
    "crushes": [],
    "airSlides": [],
    "slas": [],
    "lines": [],
    "lineChips": [
      {
        "$id": "7",
        "tickOffset": 480,
        "host": {
          "$ref": "4"
        },
        "color": 2,
        "ordinal": 0
      },
      {
        "$id": "8",
        "tickOffset": 560,
        "host": {
          "$ref": "4"
        },
        "color": 3,
        "ordinal": 0
      },
      {
        "$id": "9",
        "tickOffset": 640,
        "host": {
          "$ref": "4"
        },
        "color": 4,
        "ordinal": 0
      },
      {
        "$id": "10",
        "tickOffset": 720,
        "host": {
          "$ref": "4"
        },
        "color": 2,
        "ordinal": 1
      },
      {
        "$id": "11",
        "tickOffset": 800,
        "host": {
          "$ref": "4"
        },
        "color": 3,
        "ordinal": 1
      },
      {
        "$id": "12",
        "tickOffset": 880,
        "host": {
          "$ref": "4"
        },
        "color": 4,
        "ordinal": 1
      },
      {
        "$id": "13",
        "tickOffset": 1440,
        "host": {
          "$ref": "4"
        },
        "color": 4,
        "ordinal": 1
      },
      {
        "$id": "14",
        "tickOffset": 1520,
        "host": {
          "$ref": "4"
        },
        "color": 3,
        "ordinal": 1
      },
      {
        "$id": "15",
        "tickOffset": 1600,
        "host": {
          "$ref": "4"
        },
        "color": 2,
        "ordinal": 1
      },
      {
        "$id": "16",
        "tickOffset": 1680,
        "host": {
          "$ref": "4"
        },
        "color": 4,
        "ordinal": 0
      },
      {
        "$id": "17",
        "tickOffset": 1760,
        "host": {
          "$ref": "4"
        },
        "color": 3,
        "ordinal": 0
      },
      {
        "$id": "18",
        "tickOffset": 1840,
        "host": {
          "$ref": "4"
        },
        "color": 2,
        "ordinal": 0
      },
      {
        "$id": "19",
        "tickOffset": 960,
        "host": {
          "$ref": "4"
        },
        "color": 3,
        "ordinal": 1
      },
      {
        "$id": "20",
        "tickOffset": 1040,
        "host": {
          "$ref": "4"
        },
        "color": 2,
        "ordinal": 1
      },
      {
        "$id": "21",
        "tickOffset": 1120,
        "host": {
          "$ref": "4"
        },
        "color": 3,
        "ordinal": 1
      },
      {
        "$id": "22",
        "tickOffset": 1200,
        "host": {
          "$ref": "4"
        },
        "color": 2,
        "ordinal": 1
      },
      {
        "$id": "23",
        "tickOffset": 1280,
        "host": {
          "$ref": "4"
        },
        "color": 3,
        "ordinal": 1
      },
      {
        "$id": "24",
        "tickOffset": 1360,
        "host": {
          "$ref": "4"
        },
        "color": 2,
        "ordinal": 1
      },
      {
        "$id": "25",
        "tickOffset": 960,
        "host": {
          "$ref": "4"
        },
        "color": 3,
        "ordinal": 0
      },
      {
        "$id": "26",
        "tickOffset": 1040,
        "host": {
          "$ref": "4"
        },
        "color": 2,
        "ordinal": 0
      },
      {
        "$id": "27",
        "tickOffset": 1120,
        "host": {
          "$ref": "4"
        },
        "color": 3,
        "ordinal": 0
      },
      {
        "$id": "28",
        "tickOffset": 1200,
        "host": {
          "$ref": "4"
        },
        "color": 2,
        "ordinal": 0
      },
      {
        "$id": "29",
        "tickOffset": 1280,
        "host": {
          "$ref": "4"
        },
        "color": 3,
        "ordinal": 0
      },
      {
        "$id": "30",
        "tickOffset": 1360,
        "host": {
          "$ref": "4"
        },
        "color": 2,
        "ordinal": 0
      }
    ],
    "lineLongs": []
  }
}
或
{
  "$id": "1",
  "ApiVersion": 1,
  "TicksPerBeat": 480,
  "Selection": {
    "$id": "2",
    "StartTick": 6000,
    "Duration": -2640,
    "StartLaneIndex": 0,
    "SelectedLanesCount": 24
  },
  "Revision": "34a32dd1d390482acccb606716961d4cf72a928e8b11d6ec213472e8fcc079a2",
  "Notes": {
    "$id": "3",
    "taps": [],
    "exTaps": [],
    "holds": [],
    "slides": [
      {
        "$id": "4",
        "startWidth": 24,
        "startLaneIndex": 0,
        "stepNotes": [
          {
            "$id": "5",
            "laneIndexOffset": 0,
            "widthChange": 0,
            "tickOffset": 2400,
            "isVisible": true,
            "isCurve": false,
            "parentNote": {
              "$ref": "4"
            }
          }
        ],
        "isFitCurve": false,
        "centerlineColorName": null,
        "variant": 1,
        "startTick": 3360,
        "isExStart": false
      },
      {
        "$id": "6",
        "startWidth": 6,
        "startLaneIndex": 3,
        "stepNotes": [
          {
            "$id": "7",
            "laneIndexOffset": 0,
            "widthChange": 0,
            "tickOffset": 2400,
            "isVisible": true,
            "isCurve": false,
            "parentNote": {
              "$ref": "6"
            }
          }
        ],
        "isFitCurve": false,
        "centerlineColorName": null,
        "variant": 0,
        "startTick": 3360,
        "isExStart": false
      },
      {
        "$id": "8",
        "startWidth": 6,
        "startLaneIndex": 15,
        "stepNotes": [
          {
            "$id": "9",
            "laneIndexOffset": 0,
            "widthChange": 0,
            "tickOffset": 2400,
            "isVisible": true,
            "isCurve": false,
            "parentNote": {
              "$ref": "8"
            }
          }
        ],
        "isFitCurve": false,
        "centerlineColorName": null,
        "variant": 0,
        "startTick": 3360,
        "isExStart": false
      }
    ],
    "flicks": [],
    "damages": [],
    "airs": [],
    "airActions": [],
    "crushes": [],
    "airSlides": [],
    "slas": [],
    "lines": [],
    "lineChips": [
      {
        "$id": "10",
        "tickOffset": 480,
        "host": {
          "$ref": "6"
        },
        "color": 2,
        "ordinal": 0
      },
      {
        "$id": "11",
        "tickOffset": 560,
        "host": {
          "$ref": "6"
        },
        "color": 3,
        "ordinal": 0
      },
      {
        "$id": "12",
        "tickOffset": 640,
        "host": {
          "$ref": "6"
        },
        "color": 4,
        "ordinal": 0
      },
      {
        "$id": "13",
        "tickOffset": 720,
        "host": {
          "$ref": "8"
        },
        "color": 2,
        "ordinal": 0
      },
      {
        "$id": "14",
        "tickOffset": 800,
        "host": {
          "$ref": "8"
        },
        "color": 3,
        "ordinal": 0
      },
      {
        "$id": "15",
        "tickOffset": 880,
        "host": {
          "$ref": "8"
        },
        "color": 4,
        "ordinal": 0
      },
      {
        "$id": "16",
        "tickOffset": 1440,
        "host": {
          "$ref": "8"
        },
        "color": 4,
        "ordinal": 0
      },
      {
        "$id": "17",
        "tickOffset": 1520,
        "host": {
          "$ref": "8"
        },
        "color": 3,
        "ordinal": 0
      },
      {
        "$id": "18",
        "tickOffset": 1600,
        "host": {
          "$ref": "8"
        },
        "color": 2,
        "ordinal": 0
      },
      {
        "$id": "19",
        "tickOffset": 1680,
        "host": {
          "$ref": "6"
        },
        "color": 4,
        "ordinal": 0
      },
      {
        "$id": "20",
        "tickOffset": 1760,
        "host": {
          "$ref": "6"
        },
        "color": 3,
        "ordinal": 0
      },
      {
        "$id": "21",
        "tickOffset": 1840,
        "host": {
          "$ref": "6"
        },
        "color": 2,
        "ordinal": 0
      },
      {
        "$id": "22",
        "tickOffset": 960,
        "host": {
          "$ref": "8"
        },
        "color": 3,
        "ordinal": 0
      },
      {
        "$id": "23",
        "tickOffset": 1040,
        "host": {
          "$ref": "8"
        },
        "color": 2,
        "ordinal": 0
      },
      {
        "$id": "24",
        "tickOffset": 1120,
        "host": {
          "$ref": "8"
        },
        "color": 3,
        "ordinal": 0
      },
      {
        "$id": "25",
        "tickOffset": 1200,
        "host": {
          "$ref": "8"
        },
        "color": 2,
        "ordinal": 0
      },
      {
        "$id": "26",
        "tickOffset": 1280,
        "host": {
          "$ref": "8"
        },
        "color": 3,
        "ordinal": 0
      },
      {
        "$id": "27",
        "tickOffset": 1360,
        "host": {
          "$ref": "8"
        },
        "color": 2,
        "ordinal": 0
      },
      {
        "$id": "28",
        "tickOffset": 960,
        "host": {
          "$ref": "6"
        },
        "color": 3,
        "ordinal": 0
      },
      {
        "$id": "29",
        "tickOffset": 1040,
        "host": {
          "$ref": "6"
        },
        "color": 2,
        "ordinal": 0
      },
      {
        "$id": "30",
        "tickOffset": 1120,
        "host": {
          "$ref": "6"
        },
        "color": 3,
        "ordinal": 0
      },
      {
        "$id": "31",
        "tickOffset": 1200,
        "host": {
          "$ref": "6"
        },
        "color": 2,
        "ordinal": 0
      },
      {
        "$id": "32",
        "tickOffset": 1280,
        "host": {
          "$ref": "6"
        },
        "color": 3,
        "ordinal": 0
      },
      {
        "$id": "33",
        "tickOffset": 1360,
        "host": {
          "$ref": "6"
        },
        "color": 2,
        "ordinal": 0
      }
    ],
    "lineLongs": []
  }
}
```
好长