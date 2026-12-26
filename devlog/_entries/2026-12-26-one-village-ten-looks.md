---
slug: one-village-ten-looks
label: Look
kind: A sketch of the front end
date: 2026-12-26 20:15:00 +0000
title: One village, ten looks
summary: What should the game look like? I made a tool that shows the same living village from ten cameras and in nine art styles, and you can play with it.
cover: looks-cover.webp
cover_alt: "One picture of the village of Willowhollow, cut into seven slanted strips, each in another art style: tapestry, sprites, plain 3D, watercolour, engraving, ink and oil paint"
screens:
  - image: looks-tool.webp
    alt: "The village drawn in large pixels, with dials for pixel size, colours and outlines on the left, art styles at the top, and a row of ten camera views at the bottom"
    caption: "The tool. Cameras at the bottom, art styles at the top, dials on the left."
  - image: looks-sprites.webp
    alt: "The village seen from above at an angle, drawn in small pixels with dark outlines"
    caption: "Fine sprites, like the strategy games around the year 2000."
    close: true
  - image: looks-monitor.webp
    alt: "The village at night in large pixels, with lit windows, on a curved screen with lines across it"
    caption: "Larger sprites at night, on an old monitor."
    close: true
  - image: looks-watercolour.webp
    alt: "The village in soft watercolours with blurred edges, on paper"
    caption: "Watercolour."
    close: true
  - image: looks-oil.webp
    alt: "Houses and market stalls by the water, painted with thick brush strokes"
    caption: "Oil paint, from the village green."
    close: true
  - image: looks-storybook.webp
    alt: "The village from low down, with ink outlines and flat colours, fading into paper at the top"
    caption: "Ink, as a page in a picture book."
    close: true
  - image: looks-engraving.webp
    alt: "A map of three villages and the woods between them, drawn in black lines on cream paper, with waves for the sea"
    caption: "Engraving, as a map. The people on it really walk around."
    close: true
  - image: looks-tapestry.webp
    alt: "The village made of rows of small stitches, in darker colours"
    caption: "Tapestry. Every pixel is a stitch."
    close: true
  - image: looks-table.webp
    alt: "A square piece of land with the village on it, cut out like a cake, with earth on its sides"
    caption: "The village as a model on a table."
    close: true
  - image: looks-free.webp
    alt: "Three houses, a wheat field and a small market by the water, seen from nearby"
    caption: "The free camera, close to the ground."
    close: true
  - image: looks-galvador.webp
    alt: "The view of somebody standing in a wheat field: a grown-up and a child on a path, houses across the water, and a person in red with a crown"
    caption: "First person, as Galvador Silversong. The person in red, with the crown, is Edia Woodbrook."
---
So far, this game is letters in a terminal. It will not stay that way. But before I build a front end I have to know what it should look like, and that is hard to decide by thinking about it.

So I made a tool. It shows one village, Willowhollow, during two days of its life. The people in it do what they did in the simulation: they look for food, go fishing, eat and go to bed. Then you change how you look at them.

<p><a class="try" href="{{ '/perspectives/' | relative_url }}">Try it in your browser</a></p>

{% include screen.html n=0 %}

## Sprites

This was the idea I started with: an old city builder, where every house and every person is a small picture. These are really 3D models, drawn with few pixels and few colours, and with only nine drawings a second. Dials change all of that, so you can go from the nineties to today and stop where you like it.

<div class="pair">
{% include screen.html n=1 %}
{% include screen.html n=2 %}
</div>

## Paint

The same models can be painted instead. Watercolour is calm, and would suit the quiet parts of a story. Oil paint is better from nearby, where you can see the strokes.

<div class="pair">
{% include screen.html n=3 %}
{% include screen.html n=4 %}
</div>

## Paper and wool

The game writes a chronicle, so I also wanted looks that belong in a book. And in a world where people tell tales about their heroes, somebody would surely make a tapestry of them.

<div class="pair">
{% include screen.html n=5 %}
{% include screen.html n=6 %}
{% include screen.html n=7 %}
{% include screen.html n=8 %}
</div>

## Coming closer

The newest camera is a free one. From far away it looks down on the land, and the closer you come, the more it sinks towards the ground.

{% include screen.html n=9 %}

You can also go all the way and see the village through somebody's eyes. This is Galvador Silversong, 112 years old, carrying food to the store. Galvador led Willowhollow for one season, until the people chose Edia Woodbrook. Edia is standing on the other side of the water, with the crown.

{% include screen.html n=10 %}

Nobody placed them there for the picture. It is simply what that morning looked like for Galvador.

## Which one will it be?

I don't know yet. The game doesn't have to use only one: it could have sprites for the villages, an engraved map for the world, and ink for the book. [Try them yourself]({{ '/perspectives/' | relative_url }}), and tell me which one you would like to play.
