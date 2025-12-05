using System;
using System.IO;
using System.Text;

namespace MgAl2O4.Utils
{
    public class MLDataExporter
    {
        private StringBuilder exportSB = new StringBuilder();
        public string exportPath;

        public void StartDataExport(string logDesc)
        {
            Logger.WriteLine("Starting ML export for: {0}...", logDesc);

            exportSB.Clear();
            exportSB.Append("{\"dataset\":[");
        }

        public void FinishDataExport(string fileName)
        {
            var exportJson = exportSB.ToString();
            exportSB.Clear();

            exportJson = exportJson.Remove(exportJson.Length - 1, 1);
            exportJson += "\n]}";

            try
            {
                Directory.CreateDirectory(exportPath);
                string filePath = Path.Combine(exportPath, fileName);
                
                // 如果文件已存在，合併現有數據而不是覆蓋
                if (File.Exists(filePath))
                {
                    try
                    {
                        string existingJson = File.ReadAllText(filePath);
                        
                        // 簡單的字符串合併：提取現有和新數據的 dataset 部分
                        // 現有格式: {"dataset":[...]}
                        // 新格式: {"dataset":[...]}
                        // 目標: {"dataset":[...現有數據..., ...新數據...]}
                        
                        // 找到現有數據的 dataset 數組內容（去掉開頭的 {"dataset":[ 和結尾的 ]}）
                        int existingStart = existingJson.IndexOf('[');
                        int existingEnd = existingJson.LastIndexOf(']');
                        
                        // 找到新數據的 dataset 數組內容
                        int newStart = exportJson.IndexOf('[');
                        int newEnd = exportJson.LastIndexOf(']');
                        
                        if (existingStart >= 0 && existingEnd > existingStart && 
                            newStart >= 0 && newEnd > newStart)
                        {
                            string existingDataset = existingJson.Substring(existingStart + 1, existingEnd - existingStart - 1);
                            string newDataset = exportJson.Substring(newStart + 1, newEnd - newStart - 1);
                            
                            // 合併：如果現有數據不為空，添加逗號分隔
                            string mergedDataset = "";
                            if (!string.IsNullOrWhiteSpace(existingDataset))
                            {
                                // 移除現有數據末尾可能的逗號
                                existingDataset = existingDataset.TrimEnd(',', ' ', '\n', '\r');
                                mergedDataset = existingDataset;
                                
                                // 如果新數據不為空，添加逗號和新數據
                                if (!string.IsNullOrWhiteSpace(newDataset))
                                {
                                    newDataset = newDataset.TrimStart(' ', '\n', '\r');
                                    mergedDataset += "," + newDataset;
                                }
                            }
                            else
                            {
                                mergedDataset = newDataset.TrimStart(' ', '\n', '\r');
                            }
                            
                            // 重新組裝 JSON
                            string mergedJson = "{\"dataset\":[" + mergedDataset + "\n]}";
                            File.WriteAllText(filePath, mergedJson);
                            
                            // 計算樣本數量（簡單計算逗號數量）
                            int sampleCount = mergedDataset.Split(new[] { "}," }, StringSplitOptions.None).Length;
                            Logger.WriteLine("Merged with existing data: {0} total samples", sampleCount);
                        }
                        else
                        {
                            // 如果解析失敗，回退到覆蓋模式
                            Logger.WriteLine("Warning: Failed to parse existing data format, overwriting");
                            File.WriteAllText(filePath, exportJson);
                        }
                    }
                    catch (Exception mergeEx)
                    {
                        // 如果合併失敗，回退到覆蓋模式
                        Logger.WriteLine("Warning: Failed to merge with existing data, overwriting: {0}", mergeEx.Message);
                        File.WriteAllText(filePath, exportJson);
                    }
                }
                else
                {
                    // 文件不存在，直接寫入
                    File.WriteAllText(filePath, exportJson);
                }
            }
            catch (Exception ex)
            {
                Logger.WriteLine("Failed! Exception: {0}", ex);
            }
        }

        public void ExportValues(float[] values, int classId)
        {
            exportSB.Append("\n{\"input\":[");
            exportSB.Append(string.Join(",", values));
            exportSB.Append("], \"output\":");
            exportSB.Append(classId);
            exportSB.Append("},");
        }

        public void ExportValuesWithContext(float[] values, int classId, int contextId)
        {
            exportSB.Append("\n{\"input\":[");
            exportSB.Append(string.Join(",", values));
            exportSB.Append("], \"output\":");
            exportSB.Append(classId);
            exportSB.Append(", \"ctx\":");
            exportSB.Append(contextId);
            exportSB.Append("},");
        }
    }
}
