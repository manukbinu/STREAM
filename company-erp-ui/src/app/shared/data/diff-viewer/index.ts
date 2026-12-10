// The public surface of the diff viewer, for `shared/public-api.ts`: the component, the names it takes for properties and values, and the pure
// functions that tell what changed between two values and make a name readable, which a screen needs for its own words (an activity type, an entity).

export { DiffViewer } from './diff-viewer';
export { humanize, type DiffLabels } from './diff-format';
export { diffValues, type DiffEntry, type DiffKind, type DiffOptions, type DiffResult, type Leaf, type LeafType } from './diff';
