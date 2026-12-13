import { CheckCircle2 } from "lucide-react";
import { useToast } from "../state/ToastContext";

export function ToastHost() {
  const { notice } = useToast();
  if (!notice) {
    return null;
  }

  return (
    <div className="toast">
      <CheckCircle2 size={16} />
      {notice}
    </div>
  );
}
