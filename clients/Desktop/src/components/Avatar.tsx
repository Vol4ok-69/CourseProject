export function Avatar({ initials = "IK" }: { initials?: string }) {
  return <span className="avatar">{initials}</span>;
}
