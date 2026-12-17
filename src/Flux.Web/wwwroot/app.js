window.fluxCopy = (text) => navigator.clipboard.writeText(text);

window.fluxPrepareSave = (button) => {
  if (!button || button.dataset.bound === "1") {
    return;
  }

  button.dataset.bound = "1";
  button.addEventListener("click", async () => {
    const pre = document.querySelector(".drawer pre");
    const text = pre ? pre.innerText : "";
    if (!text || text === "Пока нет ответа Check.") {
      return;
    }

    const filename = button.dataset.filename || "request.xml";
    if (window.showSaveFilePicker) {
      try {
        const handle = await window.showSaveFilePicker({
          suggestedName: filename,
          types: [
            { description: "XML", accept: { "application/xml": [".xml"] } },
            { description: "Текст", accept: { "text/plain": [".txt"] } },
          ],
        });
        const writable = await handle.createWritable();
        await writable.write(text);
        await writable.close();
        return;
      } catch (error) {
        if (error && error.name === "AbortError") {
          return;
        }
      }
    }

    const blob = new Blob([text], { type: "application/xml;charset=utf-8" });
    const url = URL.createObjectURL(blob);
    const link = document.createElement("a");
    link.href = url;
    link.download = filename;
    document.body.appendChild(link);
    link.click();
    link.remove();
    URL.revokeObjectURL(url);
  });
};

window.fluxPrepareXlsx = (dotnet) => {
  document.querySelectorAll(".save-xlsx").forEach((button) => {
  if (!button || button.dataset.bound === "1") {
    return;
  }

  button.dataset.bound = "1";
  button.addEventListener("click", async () => {
    const filename = button.dataset.filename || "duplicates.xlsx";
    let handle = null;
    if (window.showSaveFilePicker) {
      try {
        handle = await window.showSaveFilePicker({
          suggestedName: filename,
          types: [
            {
              description: "Excel",
              accept: { "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet": [".xlsx"] },
            },
          ],
        });
      } catch (error) {
        if (error && error.name === "AbortError") {
          return;
        }
      }
    }

    const method = button.dataset.kind === "packets" ? "BuildPacketXlsx" : "BuildDuplicateXlsx";
    const base64 = await dotnet.invokeMethodAsync(method, button.dataset.goal || "");
    if (!base64) {
      return;
    }

    const binary = atob(base64);
    const bytes = new Uint8Array(binary.length);
    for (let i = 0; i < binary.length; i += 1) {
      bytes[i] = binary.charCodeAt(i);
    }

    if (handle) {
      const writable = await handle.createWritable();
      await writable.write(bytes);
      await writable.close();
      return;
    }

    const blob = new Blob([bytes], {
      type: "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
    });
    const url = URL.createObjectURL(blob);
    const link = document.createElement("a");
    link.href = url;
    link.download = filename;
    document.body.appendChild(link);
    link.click();
    link.remove();
    URL.revokeObjectURL(url);
  });
  });
};

window.fluxRevealXml = () => {
  const mark = document.querySelector(".drawer pre mark");
  if (!mark) {
    return;
  }

  mark.scrollIntoView({ block: "center", inline: "nearest" });
  const range = document.createRange();
  range.selectNodeContents(mark);
  const selection = window.getSelection();
  if (!selection) {
    return;
  }

  selection.removeAllRanges();
  selection.addRange(range);
};
