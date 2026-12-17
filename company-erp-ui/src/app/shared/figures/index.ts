// The public surface of the shared library's "figures" group: what a dashboard is made of. The stat tile (a figure a page leads with), the bar
// list (how many of each), the meter (how much of a whole, as a bar or a ring), the donut chart (one whole and its few parts) and the trend chart (a
// few counts over time). shared/public-api.ts re-exports this file as '@erp/ui'. They hold no data and ask for none: a screen gives them the figures,
// and where pressing one goes.

export { sharePercent, type FigureTone } from './figure-tone';
export { StatTile, type StatTileVariant } from './stat-tile/stat-tile';
export { BarList, type BarListItem } from './bar-list/bar-list';
export { Meter, type MeterShape } from './meter/meter';
export { DonutChart, type DonutSegment, type DonutSize } from './donut-chart/donut-chart';
export { TrendChart, type TrendSeries } from './trend-chart/trend-chart';
