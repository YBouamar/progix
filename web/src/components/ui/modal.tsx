"use client";

import * as Dialog from "@radix-ui/react-dialog";

/** Fenêtre de confirmation centrée. */
export function Modal({ open, onOpenChange, title, description, children, footer, large }: {
  open: boolean; onOpenChange: (o: boolean) => void; title: string; description?: string;
  children?: React.ReactNode; footer: React.ReactNode;
  /** Fenêtre plus large, défilante : pour y loger un formulaire de paramétrage. */
  large?: boolean;
}) {
  return (
    <Dialog.Root open={open} onOpenChange={onOpenChange}>
      <Dialog.Portal>
        <Dialog.Overlay className="fixed inset-0 z-50 bg-texte/40" />
        <Dialog.Content className={`apparition fixed left-1/2 top-1/2 z-50 w-[calc(100%-2rem)] max-h-[88vh] overflow-y-auto ${large ? "max-w-2xl" : "max-w-md"} -translate-x-1/2 -translate-y-1/2 rounded-xl bg-white p-4 shadow-2xl focus:outline-none sm:p-6`}>
          <Dialog.Title className="font-display text-lg font-bold">{title}</Dialog.Title>
          <Dialog.Description className="mt-1 text-[13px] text-secondaire">{description ?? ""}</Dialog.Description>
          {children && <div className="mt-4">{children}</div>}
          <div className="mt-6 flex flex-wrap justify-end gap-2 max-sm:[&>*]:min-h-11 max-sm:[&>*]:flex-1">{footer}</div>
        </Dialog.Content>
      </Dialog.Portal>
    </Dialog.Root>
  );
}
