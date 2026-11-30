interface StagingGroupNameProps {
  readonly name: string;
  readonly selectedForCurrentUser: boolean;
}

export const StagingGroupNameTableCellComponent = ({ name, selectedForCurrentUser }: StagingGroupNameProps) => (
  <span data-staging-group-selected={selectedForCurrentUser ? 'true' : undefined}
    style={{ display: 'inline-flex', alignItems: 'center', gap: 8, minWidth: 0, maxWidth: '100%', whiteSpace: 'nowrap' }}>
    {selectedForCurrentUser && <style>{`
      [role="row"]:has([data-staging-group-selected="true"]),
      [role="row"]:has([data-staging-group-selected="true"]) [role="cell"] {
        background-color: #edf7ef !important;
      }
      [role="row"]:has([data-staging-group-selected="true"]) {
        border-color: #b8d9c1;
      }
      [role="row"]:has([data-staging-group-selected="true"]):hover,
      [role="row"]:has([data-staging-group-selected="true"]):hover [role="cell"] {
        background-color: #e2f1e6 !important;
      }
    `}</style>}
    <span style={{ overflow: 'hidden', textOverflow: 'ellipsis' }}>{name}</span>
    {selectedForCurrentUser && <small style={{ color: '#25603b', flexShrink: 0 }}>Auto-adding active</small>}
  </span>
);
