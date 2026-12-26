export function parseRecoveryTicket(value: string): { challengeId: string; code: string } | null {
  const parts = value.trim().split('.')
  if (parts.length !== 2 || !/^[a-f0-9]{32}$/i.test(parts[0]) || !/^[a-f0-9]{32}$/i.test(parts[1])) return null
  const id = parts[0]
  return { challengeId: `${id.slice(0,8)}-${id.slice(8,12)}-${id.slice(12,16)}-${id.slice(16,20)}-${id.slice(20)}`, code: parts[1] }
}
